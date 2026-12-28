using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Api.Services.Characters;
using StoryboardStudio.Core;

var packagedRoot = File.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html"))
    ? AppContext.BaseDirectory
    : Directory.GetCurrentDirectory();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = packagedRoot });

// The content root above is chosen for static files, and it is not always the
// directory holding appsettings.json — launching from an unexpected working
// directory produced a config-less service where every integration silently
// reported "submission is off" with no error anywhere. Load the settings that
// ship beside the binary as a base layer so configuration never depends on cwd.
// Inserted at the front so environment variables and command line still win.
if (!string.Equals(Path.TrimEndingDirectorySeparator(builder.Environment.ContentRootPath),
                   Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase))
{
    var beside = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
        .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: false)
        .Build();
    builder.Configuration.Sources.Insert(0, new Microsoft.Extensions.Configuration.ChainedConfigurationSource { Configuration = beside });
}
// One workstation's own answers: where its Blender lives, which studio tree
// holds the generation weights, and whether its owner has commissioned a route.
// None of that belongs in a tracked file — the paths name somebody's machine,
// and a commissioned route committed to a repository would arrive switched on
// for everyone who cloned it. Optional, and last, so it wins over the shipped
// defaults while environment variables and the command line still win over it.
builder.Configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json"), optional: true, reloadOnChange: true);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(args);

builder.WebHost.UseUrls(builder.Configuration["Urls"] ?? "http://127.0.0.1:5179");

var dataRoot = StudioPaths.ResolveDataRoot(builder.Configuration, builder.Environment);
Directory.CreateDirectory(dataRoot);
var databasePath = Path.Combine(dataRoot, "storyboard-studio.db");
var legacyDatabasePath = Path.Combine(dataRoot, "storyboard-studio.demo.db");
if (builder.Configuration.GetConnectionString("Studio") is null && !File.Exists(databasePath) && File.Exists(legacyDatabasePath))
{
    File.Copy(legacyDatabasePath, databasePath);
}
var connectionString = builder.Configuration.GetConnectionString("Studio")
    ?? $"Data Source={databasePath};Pooling=False";

// The active project is process state and the scope is per-unit-of-work, so both
// must be registered before the context that reads them in its query filters.
builder.Services.AddSingleton<ActiveProjectRegistry>();
builder.Services.AddScoped<IProjectScope, ProjectScope>();
builder.Services.AddDbContext<StudioDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<StudioRepository>();
builder.Services.AddSingleton<ICompilerSkeletonProfiles, CompilerSkeletonProfiles>();
builder.Services.AddScoped<AssetStore>();
builder.Services.AddSingleton<CharacterCache>();
builder.Services.AddScoped<CharacterStudio>();
builder.Services.AddScoped<SfxReviewService>();
builder.Services.AddSingleton<AssetEventHub>();
builder.Services.AddSingleton<IVideoMediaProbe, FfprobeVideoMediaProbe>();
builder.Services.AddSingleton<IVideoDeliveryConverter, FfmpegVideoDeliveryConverter>();
builder.Services.AddSingleton<IVideoFrameRateConverter, FfmpegVideoFrameRateConverter>();
builder.Services.AddScoped<AuthorityLibraryService>();
builder.Services.AddScoped<ContinuityService>();
builder.Services.AddScoped<WebMcpStoryboardService>();
builder.Services.AddScoped<SceneService>();
builder.Services.AddScoped<SceneDirectionService>();
builder.Services.AddScoped<SceneBlockoutService>();
builder.Services.AddScoped<SceneMotionService>();
builder.Services.AddScoped<ScenePerformanceService>();
builder.Services.AddScoped<ScenePerformanceProposalService>();
// P04: owned motion-candidate attempts. Off until a cleared library is
// configured and the compiler route is commissioned; the runner reconciles
// what a previous run left and never resubmits anything by itself.
builder.Services.AddScoped<MotionCandidateService>();
builder.Services.AddSingleton<MotionCandidateSignal>();
builder.Services.AddHostedService<MotionCandidateRunner>();
builder.Services.AddScoped<MotionPackageExportService>();
builder.Services.AddSingleton<MotionPackageExportSignal>();
builder.Services.AddHostedService<MotionPackageExportRunner>();
builder.Services.AddScoped<SceneShotService>();
builder.Services.AddScoped<SceneBlockingService>();
builder.Services.AddScoped<SceneBlockoutRenderService>();
builder.Services.AddScoped<SceneRenderService>();
builder.Services.AddSingleton<ISceneVideoEncoder, FfmpegSceneVideoEncoder>();
// Blender is optional and found lazily, the first time the compiler is asked
// anything, so a machine without it starts exactly as it did before.
builder.Services.AddSingleton<IBlenderHost, SystemBlenderHost>();
builder.Services.AddSingleton<IBlenderLocator, BlenderLocator>();
builder.Services.AddSingleton<ICompilerGateway, CompilerGateway>();
builder.Services.AddScoped<ModelGenerationService>();
builder.Services.AddScoped<ShippingService>();
builder.Services.AddScoped<VisualConsistencyService>();
builder.Services.AddScoped<TimelineService>();
builder.Services.AddScoped<QwenVoiceService>();
builder.Services.AddScoped<VoiceSynthesisService>();
builder.Services.AddScoped<AudioMasteringService>();
builder.Services.AddSingleton<IFilmEncoder, FfmpegFilmEncoder>();
builder.Services.AddScoped<FilmExportService>();
builder.Services.AddScoped<ProductionExportService>();
builder.Services.AddScoped<PortableProjectImportService>();
builder.Services.AddSingleton<IProviderCredentialStore, ProviderCredentialStore>();
builder.Services.AddSingleton<PairingService>();
builder.Services.AddSingleton<ICodexRuntime, CodexRuntime>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddScoped<DiagnosticBundleService>();
builder.Services.AddHostedService<ScheduledBackupWorker>();
builder.Services.AddSingleton<GenerationJobSignal>();
builder.Services.AddHostedService<GenerationJobWorker>();
builder.Services.AddScoped<GenerationJobLeaseService>();
builder.Services.AddSingleton<BuildIdentityService>();
builder.Services.AddScoped<RuntimeReadinessService>();
builder.Services.AddScoped<GenerationOrchestrator>();
builder.Services.AddScoped<GenerationPreflightService>();
builder.Services.AddScoped<MusicGenerationService>();
builder.Services.AddScoped<MusicCompositionService>();
builder.Services.AddScoped<LocalScoreService>();
builder.Services.AddScoped<AudioGenerationJobService>();
builder.Services.AddScoped<AssetImageGenerationService>();
builder.Services.AddScoped<ImageCutoutService>();
builder.Services.AddScoped<NewAngleService>();
builder.Services.AddScoped<BlockoutMotionService>();
// V01: video destinations with no adapter yet register a profile on their own;
// hosted destinations are registered with their adapter below.
builder.Services.AddScoped<VideoPlanningService>();
builder.Services.AddScoped<VideoGuideExchangeService>();
builder.Services.AddScoped<H3PacketDiagnosticsService>();
// V01b: hosted video destinations share one service, one set of routes and one
// job runner; nothing is uploaded until the artist approves the exact files and
// estimate. Meta Muse Video 2, a paid route, is the first; its key has its own slot.
builder.Services.AddSingleton<IMetaCredentialStore, MetaCredentialStore>();
builder.Services.AddSingleton<IHostedVideoTools, FfmpegHostedVideoTools>();
builder.Services.AddScoped<HostedVideoService>();
builder.Services.AddSingleton(sp => new WorkflowLibrary(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IWebHostEnvironment>()));
builder.Services.AddSingleton<ComfyUiInstallCheck>();
builder.Services.AddSingleton<GenerationSettingsStore>();
// Step-by-step progress for Framewright's own ComfyUI prompts, read from the
// websocket under the job's client id. Without it jobs show queue position only.
if (builder.Configuration.GetValue("Integrations:ComfyUi:LiveProgress", true))
    builder.Services.AddSingleton<IComfyUiProgressSource, WebSocketComfyUiProgressSource>();
builder.Services.AddSingleton<IGenerationAdapter, LocalProofGenerationAdapter>();
builder.Services.AddSingleton<IGenerationAdapter, ComfyUiGenerationAdapter>();
builder.Services.AddSingleton<IGenerationAdapter, ComfyUiVideoGenerationAdapter>();
builder.Services.AddSingleton<IGenerationAdapter, ComfyUiCutoutAdapter>();
builder.Services.AddSingleton<IGenerationAdapter, ComfyUiNewAngleAdapter>();
builder.Services.AddSingleton<IGenerationAdapter, ComfyUiBlockoutMotionAdapter>();
builder.Services.AddSingleton<IGenerationAdapter, OpenAiImageGenerationAdapter>();
builder.Services.AddSingleton<IGenerationAdapter, CodexImageGenerationAdapter>();
builder.Services.AddHostedVideoDestination<MetaMuseVideoDestination>();
builder.Services.AddHttpClient("integration-probe", client => client.Timeout = TimeSpan.FromSeconds(3));
builder.Services.AddHttpClient("comfyui-generation", client => client.Timeout = TimeSpan.FromMinutes(12));
builder.Services.AddHttpClient("openai-generation", client => client.Timeout = TimeSpan.FromMinutes(8));
builder.Services.AddHttpClient(MetaMuseVideoAdapter.ClientName, client => client.Timeout = TimeSpan.FromMinutes(5));
builder.Services.AddHttpClient("qwen-voice-worker-health", client => client.Timeout = TimeSpan.FromSeconds(3));
builder.Services.AddHttpClient("qwen-voice-worker", client => client.Timeout = TimeSpan.FromMinutes(30));
builder.Services.AddHttpClient("yue2-health", client => client.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddHttpClient("yue2-generation", client => client.Timeout = Timeout.InfiniteTimeSpan);
builder.Services.AddSingleton<IntegrationDiscoveryService>();
builder.Services.AddMcpServer().WithHttpTransport(options => options.Stateless = true).WithTools<FramewrightMcpTools>().WithTools<CharacterMcpTools>();
builder.Services.AddProblemDetails();
// FormOptions defaults to roughly 128 MB and Kestrel defaults to roughly
// 30 MB. Media imports deliberately support up to 500 MB, so the form parser
// and request feature must agree with the app's own streaming limits.
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = PortableProjectImportService.MaxPackageBytes + AssetStore.MultipartOverheadBytes);
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    if (context.Request.Path.StartsWithSegments("/mcp") &&
        !trustedLocal)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { error = "Framewright MCP is workstation-local." });
        return;
    }
    await next();
});
app.Use(async (context, next) =>
{
    var requestSize = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
    if (requestSize is { IsReadOnly: false } && HttpMethods.IsPost(context.Request.Method))
    {
        if (context.Request.Path.Equals("/api/assets/images", StringComparison.OrdinalIgnoreCase))
            requestSize.MaxRequestBodySize = AssetStore.MaxImageRequestBytes;
        else if (context.Request.Path.StartsWithSegments("/api/scenes", StringComparison.OrdinalIgnoreCase) &&
                 context.Request.Path.Value?.EndsWith("/shot-stills", StringComparison.OrdinalIgnoreCase) == true)
            requestSize.MaxRequestBodySize = AssetStore.MaxImageRequestBytes;
        else if (context.Request.Path.StartsWithSegments("/api/scene-renders", StringComparison.OrdinalIgnoreCase) &&
                 context.Request.Path.Value?.Contains("/frames/", StringComparison.OrdinalIgnoreCase) == true)
            requestSize.MaxRequestBodySize = AssetStore.MaxImageRequestBytes;
        else if (context.Request.Path.StartsWithSegments("/api/assets/media", StringComparison.OrdinalIgnoreCase))
            requestSize.MaxRequestBodySize = AssetStore.MaxMediaRequestBytes;
        else if (context.Request.Path.Equals("/api/assets/models", StringComparison.OrdinalIgnoreCase))
            requestSize.MaxRequestBodySize = AssetStore.MaxModelRequestBytes;
        else if (context.Request.Path.Equals("/api/projects/import", StringComparison.OrdinalIgnoreCase))
            requestSize.MaxRequestBodySize = PortableProjectImportService.MaxPackageBytes + AssetStore.MultipartOverheadBytes;
    }
    var pairing = context.RequestServices.GetRequiredService<PairingService>();
    var allowLan = app.Configuration.GetValue("Studio:AllowLan", false);
    var remoteAddress = context.Connection.RemoteIpAddress;
    var loopback = IsTrustedLocalCaller(remoteAddress, app.Configuration);
    if (!allowLan && !loopback)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { error = "Framewright is loopback-only until tablet pairing is explicitly enabled." });
        return;
    }
    var pairingPath = context.Request.Path.StartsWithSegments("/api/pairing");
    if (allowLan && !loopback && context.Request.Path.StartsWithSegments("/api") && !pairingPath && !pairing.Validate(context.Request.Cookies[PairingService.CookieName]))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "Pair this tablet with the workstation before opening production data." });
        return;
    }
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers.Append("Permissions-Policy", "camera=(), microphone=(), geolocation=(), tools=(self)");
    context.Response.Headers.Append("Content-Security-Policy", "default-src 'self'; img-src 'self' blob: data:; media-src 'self' blob:; style-src 'self' 'unsafe-inline'; script-src 'self'; connect-src 'self' blob:");
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache" });

app.MapGet("/health", (BuildIdentityService build) => Results.Ok(new { status = "live", mode = "local-first", time = DateTimeOffset.UtcNow, build = build.Current }));
app.MapGet("/health/live", (BuildIdentityService build) => Results.Ok(new { status = "live", time = DateTimeOffset.UtcNow, build = build.Current }));
app.MapGet("/health/ready", async Task<IResult> (
    RuntimeReadinessService readiness,
    CancellationToken cancellationToken) =>
{
    var status = await readiness.InspectAsync(cancellationToken);
    return status.Status == "NotReady"
        ? Results.Json(status, statusCode: StatusCodes.Status503ServiceUnavailable)
        : Results.Ok(status);
});
app.MapGet("/api/runtime/status", async (
    RuntimeReadinessService readiness,
    CancellationToken cancellationToken) => Results.Ok(await readiness.InspectAsync(cancellationToken)));
app.MapGet("/api/pairing/status", (HttpContext context, PairingService pairing) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    return Results.Ok(pairing.Status(trustedLocal, trustedLocal || pairing.Validate(context.Request.Cookies[PairingService.CookieName])));
});
app.MapPost("/api/pairing/start", (HttpContext context, PairingService pairing) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    return trustedLocal ? Results.Ok(pairing.Rotate(true)) : Results.StatusCode(StatusCodes.Status403Forbidden);
});
app.MapPost("/api/pairing/revoke", (HttpContext context, PairingService pairing) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    return trustedLocal ? Results.Ok(pairing.RevokeAll(true)) : Results.StatusCode(StatusCodes.Status403Forbidden);
});
app.MapPost("/api/pairing/claim", (PairingClaimRequest request, HttpContext context, PairingService pairing) =>
{
    var clientKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown"; var token = pairing.Claim(request.Code, clientKey);
    if (token is null) return Results.BadRequest(new { error = "The pairing code is invalid, expired, or temporarily rate-limited." });
    context.Response.Cookies.Append(PairingService.CookieName, token, new CookieOptions { HttpOnly = true, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = TimeSpan.FromHours(12), IsEssential = true });
    return Results.Ok(pairing.Status(false, true));
});
app.MapGet("/api/studio", async (StudioRepository repository, CancellationToken cancellationToken)
    => Results.Ok(await repository.GetSnapshotAsync(cancellationToken)));
app.MapPut("/api/project", async Task<IResult> (UpdateProjectRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.UpdateProjectAsync(request, cancellationToken)));

// Project selection is server-side state rather than a header or route prefix, so
// the snapshot shape stays intact and the whole front end keeps working unchanged.
app.MapGet("/api/projects", async (StudioRepository repository, CancellationToken cancellationToken)
    => Results.Ok(await repository.ListProjectsAsync(cancellationToken)));
app.MapPost("/api/projects", async Task<IResult> (CreateProjectRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.CreateProjectAsync(request, cancellationToken)));
app.MapPost("/api/projects/{projectId:guid}/activate", async Task<IResult> (
    Guid projectId, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.ActivateProjectAsync(projectId, cancellationToken)));
// Refused while active, and refused for the last project. Ratified evidence needs
// the same explicit acceptance a shot deletion does.
app.MapDelete("/api/projects/{projectId:guid}", async Task<IResult> (
    Guid projectId, bool? acceptRatifiedLoss, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.DeleteProjectAsync(projectId, acceptRatifiedLoss ?? false, cancellationToken)));
app.MapPut("/api/shots/order", async Task<IResult> (ReorderShotsRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.ReorderShotsAsync(request, cancellationToken)));
app.MapGet("/api/shots/{shotId:guid}/continuity", async Task<IResult> (Guid shotId, ContinuityService continuity, CancellationToken cancellationToken) =>
{
    var report = await continuity.EvaluateAsync(shotId, cancellationToken);
    return report is null ? Results.NotFound() : Results.Ok(report);
});
app.MapGet("/api/integrations", async (IntegrationDiscoveryService discovery, CancellationToken cancellationToken)
    => Results.Ok(await discovery.InspectAsync(cancellationToken)));
app.MapGet("/api/credentials/openai", (HttpContext context, IProviderCredentialStore credentials) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    return trustedLocal ? Results.Ok(credentials.GetOpenAiStatus()) : Results.StatusCode(StatusCodes.Status403Forbidden);
});
app.MapPost("/api/credentials/openai", (SaveCredentialRequest request, HttpContext context, IProviderCredentialStore credentials) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    if (!trustedLocal || context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    try { credentials.SaveOpenAiApiKey(request.ApiKey); return Results.Ok(credentials.GetOpenAiStatus()); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (PlatformNotSupportedException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
app.MapDelete("/api/credentials/openai", (HttpContext context, IProviderCredentialStore credentials) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    if (!trustedLocal || context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    credentials.DeleteOpenAiApiKey();
    return Results.Ok(credentials.GetOpenAiStatus());
});
// V01b: the Meta key, in its own Windows user slot. Only its status is ever
// returned; saving and deleting are for the workstation itself.
app.MapGet("/api/integrations/meta/credential", (HttpContext context, IMetaCredentialStore credentials) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    return trustedLocal ? Results.Ok(credentials.GetStatus()) : Results.StatusCode(StatusCodes.Status403Forbidden);
});
app.MapPut("/api/integrations/meta/credential", (SaveCredentialRequest request, HttpContext context, IMetaCredentialStore credentials) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    if (!trustedLocal || context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    try { credentials.SaveApiKey(request.ApiKey); return Results.Ok(credentials.GetStatus()); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (PlatformNotSupportedException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
app.MapDelete("/api/integrations/meta/credential", (HttpContext context, IMetaCredentialStore credentials) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    if (!trustedLocal || context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    credentials.DeleteApiKey();
    return Results.Ok(credentials.GetStatus());
});
// Production setup's generation switches. Reading is open to any paired
// session so a tablet can show the state; changing it, or making the
// workstation probe an address, is for the workstation itself.
app.MapGet("/api/setup/generation", (HttpContext context, GenerationSettingsStore settings)
    => Results.Ok(settings.Describe(IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration))));
app.MapPut("/api/setup/generation", (GenerationSetupChange change, HttpContext context, GenerationSettingsStore settings) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    if (!trustedLocal || context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var problem = settings.Save(change);
    return problem is null ? Results.Ok(settings.Describe(true)) : Results.BadRequest(new { error = problem });
});
app.MapPost("/api/setup/comfyui/test", async (ComfyUiConnectionTestRequest request, HttpContext context, GenerationSettingsStore settings, IHttpClientFactory clients, ComfyUiInstallCheck installCheck, CancellationToken cancellationToken) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    if (!trustedLocal || context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var problem = settings.ValidateEndpoint(request.Endpoint);
    if (problem is not null) return Results.Ok(new ComfyUiConnectionTest(false, problem));
    // Read-only: the queue listing is the same probe discovery already makes.
    string detail;
    try
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var response = await clients.CreateClient("integration-probe").GetAsync($"{request.Endpoint.Trim().TrimEnd('/')}/queue", timeout.Token);
        if (!response.IsSuccessStatusCode)
            return Results.Ok(new ComfyUiConnectionTest(false, $"Something answered, but not like ComfyUI (HTTP {(int)response.StatusCode}). Check the address and port."));
        using var json = await System.Text.Json.JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(timeout.Token), cancellationToken: timeout.Token);
        var running = json.RootElement.TryGetProperty("queue_running", out var r) && r.ValueKind == System.Text.Json.JsonValueKind.Array ? r.GetArrayLength() : 0;
        var pending = json.RootElement.TryGetProperty("queue_pending", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Array ? p.GetArrayLength() : 0;
        detail = running + pending == 0 ? "Connected. ComfyUI's queue is idle." : $"Connected. ComfyUI is busy with {running} running and {pending} waiting.";
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
    {
        return Results.Ok(new ComfyUiConnectionTest(false, "Nothing answered at this address. Start ComfyUI, then test again."));
    }
    // Then ask, still read-only, whether it has every node and model file the
    // configured workflows select, so a missing file shows up here rather than
    // as a failed render.
    using var inventory = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    inventory.CancelAfter(TimeSpan.FromSeconds(20));
    try
    {
        var workflows = await installCheck.CheckConfiguredAsync(new Uri(request.Endpoint.Trim().TrimEnd('/') + "/"), inventory.Token);
        var missing = workflows.Count(item => item.State == "Missing");
        var mismatched = workflows.Count(item => item.State == "Mismatch");
        if (missing > 0) detail += $" {missing} of {workflows.Count} workflows need files or nodes that ComfyUI doesn't have yet.";
        if (mismatched > 0) detail += $" {mismatched} of {workflows.Count} workflow{(mismatched == 1 ? " leaves" : "s leave")} out inputs that ComfyUI's nodes require, so ComfyUI would refuse {(mismatched == 1 ? "it" : "them")}.";
        if (missing == 0 && mismatched == 0 && workflows.Count > 0 && workflows.All(item => item.State == "Ready")) detail += " It has everything the configured workflows use.";
        return Results.Ok(new ComfyUiConnectionTest(true, detail, workflows));
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        return Results.Ok(new ComfyUiConnectionTest(true, detail + " The model check took too long and was skipped."));
    }
});
app.MapGet("/api/generation/adapters", (GenerationOrchestrator orchestrator) => Results.Ok(orchestrator.ListAdapters()));
// A failure the artist has seen stays seen. Dismissal used to live in the page,
// so every reload brought back every failure a project had ever had, for ever.
app.MapPost("/api/jobs/{jobId:guid}/acknowledge", async Task<IResult> (
    Guid jobId, StudioDbContext db, TimeProvider clock, CancellationToken cancellationToken) =>
{
    var job = await db.Jobs.SingleOrDefaultAsync(candidate => candidate.Id == jobId, cancellationToken);
    if (job is null) return Results.NotFound();
    // Only a terminal state can be acknowledged: work still running is not
    // something to wave away, and hiding it would hide a job still holding a
    // lease.
    if (job.State != JobState.Failed.ToString() && job.State != JobState.Cancelled.ToString())
        return Results.BadRequest(new { error = "Only a failed or cancelled job can be acknowledged." });
    job.AcknowledgedAt ??= clock.GetUtcNow();
    await db.SaveChangesAsync(cancellationToken);
    return Results.NoContent();
});

app.MapGet("/api/jobs/{jobId:guid}", async Task<IResult> (
    Guid jobId, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.JobAsync(jobId, cancellationToken)));

app.MapPost("/api/jobs/{jobId:guid}/retry", async Task<IResult> (
    Guid jobId, GenerationOrchestrator orchestrator, AssetImageGenerationService assetGeneration,
    AudioGenerationJobService audioGeneration, SceneRenderService sceneRenders,
    ModelGenerationService models, FilmExportService films,
    StudioRepository repository, StudioDbContext db, GenerationJobSignal queue,
    CancellationToken cancellationToken) =>
{
    var workType = await db.Jobs.Where(x => x.Id == jobId).Select(x => x.WorkType).SingleOrDefaultAsync(cancellationToken);
    if (string.Equals(workType, FilmExportService.WorkType, StringComparison.Ordinal))
    {
        var again = await films.RetryAsync(jobId, cancellationToken);
        if (again.Kind != RepositoryResultKind.Ok || again.Value is null) return ToHttpResult(again);
        await queue.QueueAsync(again.Value.Id, cancellationToken);
        return Results.Accepted($"/api/jobs/{again.Value.Id}", again.Value);
    }
    // A model job is retried as itself: the same frozen packet, the steps
    // already on disk adopted. The generic path below wants a manifest a
    // model job never had, and answered the dock's Retry button with 409.
    if (string.Equals(workType, ModelGenerationService.ModelWorkType, StringComparison.Ordinal))
    {
        var again = await models.RetryAsync(jobId, cancellationToken);
        if (again.Kind != RepositoryResultKind.Ok || again.Value is null) return ToHttpResult(again);
        await queue.QueueAsync(again.Value.Id, cancellationToken);
        return Results.Accepted($"/api/jobs/{again.Value.Id}", again.Value);
    }
    if (string.Equals(workType, SceneRenderService.WorkType, StringComparison.Ordinal))
    {
        var retried = await sceneRenders.RetryAsync(jobId, cancellationToken);
        if (retried.Kind != RepositoryResultKind.Ok || retried.Value is null) return ToHttpResult(retried);
        return ToHttpResult(await repository.JobAsync(retried.Value.JobId, cancellationToken));
    }
    var result = string.Equals(workType, "Asset", StringComparison.Ordinal)
        ? await assetGeneration.RetryAsync(jobId, cancellationToken)
        : string.Equals(workType, AudioGenerationJobService.VoiceWorkType, StringComparison.Ordinal)
            || string.Equals(workType, AudioGenerationJobService.MusicWorkType, StringComparison.Ordinal)
            || string.Equals(workType, AudioGenerationJobService.VoiceDesignWorkType, StringComparison.Ordinal)
        ? await audioGeneration.RetryAsync(jobId, cancellationToken)
        : await orchestrator.RetryAsync(jobId, cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});
app.MapMcp("/mcp");
app.MapGet("/api/workflows", (WorkflowLibrary library) => Results.Ok(library.ValidateAll().Select(workflow => new
{
    workflow.Id,
    workflow.Name,
    workflow.Kind,
    workflow.Summary,
    workflow.Valid,
    workflow.Problems,
    capabilities = workflow.Capabilities ?? [],
    workflow.MaxReferenceImages,
    workflow.Outputs
})));
app.MapGet("/api/manifests/{manifestId:guid}/preflight", async Task<IResult> (
    Guid manifestId, string adapterId, GenerationPreflightService preflight, CancellationToken cancellationToken) =>
    ToHttpResult(await preflight.InspectAsync(manifestId, adapterId, cancellationToken)));
app.MapGet("/api/shots/{shotId:guid}/draft-workflow", async Task<IResult> (
    Guid shotId, bool? useSketch, bool? useCurrentFrame, StudioRepository repository, WorkflowLibrary library,
    IConfiguration configuration, CancellationToken cancellationToken) =>
{
    var snapshot = await repository.GetSnapshotAsync(cancellationToken);
    var shot = snapshot.Shots.SingleOrDefault(item => item.Id == shotId);
    if (shot is null) return Results.NotFound();
    var sketch = await repository.GetSketchAsync(shotId, cancellationToken);
    var usesComposition = useSketch ?? sketch?.CompositionAssetId is not null;
    var hasVisualReferences = shot.ReferenceIds.Any(referenceId =>
        snapshot.References.Any(reference => reference.Id == referenceId && reference.ImageAssetId is not null));
    var configKey = useCurrentFrame == true
        ? "Integrations:ComfyUi:ExternalCurrentFrameWorkflowPath"
        : usesComposition
        ? "Integrations:ComfyUi:ExternalWorkflowPath"
        : hasVisualReferences
            ? "Integrations:ComfyUi:ExternalReferenceWorkflowPath"
            : "Integrations:ComfyUi:ExternalTextWorkflowPath";
    var configured = configuration[configKey] ?? string.Empty;
    var configuredFile = Path.GetFileName(configured.Replace('\\', Path.DirectorySeparatorChar));
    var entry = library.LoadIndex().FirstOrDefault(item =>
        item.ConfigKey.Equals(configKey, StringComparison.OrdinalIgnoreCase)
        && item.File.Equals(configuredFile, StringComparison.OrdinalIgnoreCase));
    var fallbackName = string.IsNullOrWhiteSpace(configuredFile)
        ? "Workflow not configured"
        : Path.GetFileNameWithoutExtension(configuredFile).Replace('-', ' ');
    return Results.Ok(new DraftWorkflowSummary(
        entry?.Id ?? fallbackName.Replace(' ', '-').ToLowerInvariant(),
        entry?.Name ?? fallbackName,
        useCurrentFrame == true ? "Current frame edit" : usesComposition ? "Sketch guided" : hasVisualReferences ? "Reference guided" : "Text to image",
        entry?.Summary ?? "Configured ComfyUI workflow.",
        usesComposition,
        entry?.Capabilities ?? [],
        entry?.MaxReferenceImages ?? 0));
});
app.MapGet("/api/music/local/status", async (LocalScoreService score, CancellationToken cancellationToken)
    => Results.Ok(await score.StatusAsync(cancellationToken)));
app.MapPost("/api/music/local/plan", async Task<IResult> (
    LocalPlanRequest request, LocalScoreService score, HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    return ToHttpResult(await score.SaveAsync(request, cancellationToken));
});
app.MapPost("/api/music/revisions/{revisionId:guid}/local-render", async Task<IResult> (
    Guid revisionId, LocalScoreOptions options, AudioGenerationJobService audioGeneration,
    GenerationJobSignal queue, HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var result = await audioGeneration.EnqueueMusicAsync(new RenderMusicRequest(revisionId, options), cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});
app.MapPost("/api/music/local/references/{assetId:guid}/measure", async Task<IResult> (
    Guid assetId, ReferenceWindow window, LocalScoreService score, HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    return await score.InspectAsync(assetId, window, null, cancellationToken);
});
app.MapPost("/api/music/local/references/{assetId:guid}/sketch", async Task<IResult> (
    Guid assetId, SketchRequest input, LocalScoreService score, HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    return await score.InspectAsync(assetId, null, input, cancellationToken);
});
app.MapGet("/api/music/local/{renderId:guid}/files/{file}", async (
    Guid renderId, string file, LocalScoreService score, CancellationToken cancellationToken)
    => await score.ArtifactAsync(renderId, file, cancellationToken));
app.MapGet("/api/music/status", async (MusicGenerationService music, CancellationToken cancellationToken)
    => Results.Ok(await music.StatusAsync(cancellationToken)));
app.MapGet("/api/music/compositions", async (MusicCompositionService compositions, CancellationToken cancellationToken)
    => Results.Ok(await compositions.ListAsync(cancellationToken)));
app.MapGet("/api/music/compositions/{compositionId:guid}", async Task<IResult> (
    Guid compositionId, MusicCompositionService compositions, CancellationToken cancellationToken)
    => ToHttpResult(await compositions.GetAsync(compositionId, cancellationToken)));
app.MapPost("/api/music/compositions", async Task<IResult> (
    CreateMusicCompositionRequest request, MusicCompositionService compositions,
    HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    return ToHttpResult(await compositions.CreateAsync(request, cancellationToken));
});
app.MapPost("/api/music/compositions/{compositionId:guid}/revisions", async Task<IResult> (
    Guid compositionId, CreateMusicRevisionRequest request, MusicCompositionService compositions,
    HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    return ToHttpResult(await compositions.ReviseAsync(compositionId, request, cancellationToken));
});
app.MapPost("/api/music/compositions/{compositionId:guid}/edit", async Task<IResult> (
    Guid compositionId, EditMusicCompositionRequest request, MusicCompositionService compositions,
    HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    return ToHttpResult(await compositions.EditWithCodexAsync(compositionId, request, cancellationToken));
});
app.MapPost("/api/music/revisions/{revisionId:guid}/render", async Task<IResult> (
    Guid revisionId, AudioGenerationJobService audioGeneration,
    GenerationJobSignal queue, HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var result = await audioGeneration.EnqueueMusicAsync(new RenderMusicRequest(revisionId), cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});

app.MapGet("/api/assets", async (bool? includeArchived, AssetStore assets, CancellationToken cancellationToken)
    => Results.Ok(await assets.ListAsync(includeArchived == true, cancellationToken)));
app.MapGet("/api/assets/{assetId:guid}/revisions", async Task<IResult> (Guid assetId, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.ListRevisionsAsync(assetId, cancellationToken)));
app.MapPost("/api/assets/{assetId:guid}/revisions", async Task<IResult> (Guid assetId, AddAssetRevisionRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.AddRevisionAsync(assetId, request, cancellationToken)));
app.MapPost("/api/assets/{assetId:guid}/make-current", async Task<IResult> (Guid assetId, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.PromoteRevisionAsync(assetId, cancellationToken)));
app.MapPost("/api/assets/generate-image", async Task<IResult> (
    GenerateAssetImageRequest request, AssetImageGenerationService generation, GenerationJobSignal queue,
    HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var result = await generation.EnqueueAsync(request, cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});
// Cut out: what it can do for this picture (asking ComfyUI's own lists, read
// only), and the explicit click that queues it. The picture stays in its stack.
app.MapGet("/api/assets/{assetId:guid}/cutout-readiness", async Task<IResult> (Guid assetId, ImageCutoutService cutouts, CancellationToken cancellationToken)
    => ToHttpResult(await cutouts.ReadinessAsync(assetId, cancellationToken)));
app.MapPost("/api/assets/{assetId:guid}/cutout", async Task<IResult> (
    Guid assetId, ImageCutoutService cutouts, GenerationJobSignal queue, HttpContext context, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var result = await cutouts.EnqueueAsync(assetId, cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});
app.MapPut("/api/assets/{assetId:guid}", async Task<IResult> (Guid assetId, UpdateAssetRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.UpdateAsync(assetId, request, cancellationToken)));
// Approve, send back with a reason, or return to Pending. A person's decision
// about one revision; nothing automatic calls this.
app.MapPost("/api/assets/{assetId:guid}/review", async Task<IResult> (Guid assetId, SetAssetReviewDecisionRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.SetReviewDecisionAsync(assetId, request, cancellationToken)));

// Sound review: the sounds a MOSS list asks for, their takes, and a person's
// decision about each. Choosing folders and exporting touch the file system,
// so those two only answer this workstation's own page.
app.MapGet("/api/sfx-review", async (SfxReviewService sounds, CancellationToken cancellationToken)
    => Results.Ok(await sounds.BoardAsync(cancellationToken)));
app.MapPut("/api/sfx-review/sources", async Task<IResult> (SetSfxReviewSourcesRequest request, HttpContext context, SfxReviewService sounds, CancellationToken cancellationToken) =>
{
    if (!IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration) || context.Request.Headers["X-Storyboard-Studio"] != "1")
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    return ToHttpResult(await sounds.SetSourcesAsync(request, cancellationToken));
});
app.MapPost("/api/sfx-review/sounds/{name}/decision", async Task<IResult> (string name, SetSfxReviewDecisionRequest request, SfxReviewService sounds, CancellationToken cancellationToken)
    => ToHttpResult(await sounds.DecideAsync(name, request, cancellationToken)));
app.MapGet("/api/sfx-review/takes/{sha256}/audio", async Task<IResult> (string sha256, SfxReviewService sounds, CancellationToken cancellationToken) =>
{
    var path = await sounds.TakeFileAsync(sha256, cancellationToken);
    return path is null ? Results.NotFound() : Results.File(path, "audio/wav", enableRangeProcessing: true);
});
app.MapPost("/api/sfx-review/export", async Task<IResult> (HttpContext context, SfxReviewService sounds, CancellationToken cancellationToken) =>
{
    if (!IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration) || context.Request.Headers["X-Storyboard-Studio"] != "1")
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    return ToHttpResult(await sounds.ExportAsync(cancellationToken));
});
app.MapPost("/api/assets/{assetId:guid}/archive", async Task<IResult> (Guid assetId, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.SetArchivedAsync(assetId, true, cancellationToken)));
app.MapPost("/api/assets/{assetId:guid}/restore", async Task<IResult> (Guid assetId, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.SetArchivedAsync(assetId, false, cancellationToken)));
// Handing approved assets to a game: an engine-neutral bundle of files and a
// manifest, written as a new folder under a configured destination or
// downloaded as a zip. Destinations come from configuration only; the browser
// names one, it never supplies a path. See docs/GAME_BUNDLE.md.
app.MapGet("/api/shipping/targets", (ShippingService shipping) => Results.Ok(shipping.Targets()));
app.MapPost("/api/shipping/preview", async Task<IResult> (ShipAssetsRequest request, ShippingService shipping, CancellationToken cancellationToken)
    => ToHttpResult(await shipping.PreviewAsync(request, cancellationToken)));
app.MapPost("/api/shipping/ship", async Task<IResult> (ShipAssetsRequest request, ShippingService shipping, CancellationToken cancellationToken)
    => ToHttpResult(await shipping.ShipAsync(request, cancellationToken)));
app.MapPost("/api/shipping/zip", async Task<IResult> (ShipAssetsRequest request, HttpContext context, ShippingService shipping, CancellationToken cancellationToken) =>
{
    var zipped = await shipping.ZipAsync(request, cancellationToken);
    if (zipped.Kind != RepositoryResultKind.Ok)
        return ToHttpResult(new RepositoryResult<ShipmentReceipt>(null, zipped.Kind, zipped.Error));
    var (path, receipt) = zipped.Value;
    context.Response.Headers["X-Framewright-Bundle-Items"] = receipt.ItemCount.ToString(CultureInfo.InvariantCulture);
    context.Response.Headers["X-Framewright-Bundle-Skipped"] = receipt.SkippedCount.ToString(CultureInfo.InvariantCulture);
    // The temporary zip removes itself once the download stream closes.
    var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
    return Results.File(stream, "application/zip", $"{receipt.BundleName}.zip");
});
app.MapGet("/api/asset-collections", async (AssetStore assets, CancellationToken cancellationToken)
    => Results.Ok(await assets.ListCollectionsAsync(cancellationToken)));
app.MapPost("/api/asset-collections", async Task<IResult> (CreateAssetCollectionRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.CreateCollectionAsync(request, cancellationToken)));
app.MapPut("/api/asset-collections/{collectionId:guid}", async Task<IResult> (Guid collectionId, UpdateAssetCollectionRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.UpdateCollectionAsync(collectionId, request, cancellationToken)));
app.MapDelete("/api/asset-collections/{collectionId:guid}", async (Guid collectionId, AssetStore assets, CancellationToken cancellationToken)
    => await assets.DeleteCollectionAsync(collectionId, cancellationToken) ? Results.NoContent() : Results.NotFound());
// A model's thumbnail. Rendered once by whichever browser first needs it and
// kept by content hash, so the library shows what a model looks like without
// this studio ever opening a 3D file on the server.
app.MapGet("/api/assets/posters", async (AssetStore assets, CancellationToken cancellationToken)
    => Results.Ok(await assets.PosteredAssetsAsync(cancellationToken)));
app.MapGet("/api/assets/{assetId:guid}/poster", async Task<IResult> (
    Guid assetId, AssetStore assets, CancellationToken cancellationToken) =>
{
    var path = await assets.PosterFileAsync(assetId, cancellationToken);
    return path is null ? Results.NotFound() : Results.File(path, "image/png");
});
app.MapPut("/api/assets/{assetId:guid}/poster", async Task<IResult> (
    Guid assetId, HttpRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.SavePosterAsync(assetId, request.Body, cancellationToken)));

// Where everything is used, in one answer, so the library grid can mark what
// is in play without asking a question per card.
app.MapGet("/api/assets/usage", async (AssetStore assets, CancellationToken cancellationToken)
    => Results.Ok(await assets.UsageAsync(cancellationToken)));
app.MapGet("/api/asset-placements", async (Guid? assetId, Guid? shotId, AssetStore assets, CancellationToken cancellationToken)
    => Results.Ok(await assets.ListPlacementsAsync(assetId, shotId, cancellationToken)));
app.MapPost("/api/assets/{assetId:guid}/placements", async Task<IResult> (Guid assetId, CreateAssetPlacementRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.PlaceAsync(assetId, request, cancellationToken)));
app.MapDelete("/api/asset-placements/{placementId:guid}", async (Guid placementId, AssetStore assets, CancellationToken cancellationToken)
    => await assets.RemovePlacementAsync(placementId, cancellationToken) ? Results.NoContent() : Results.NotFound());
app.MapGet("/api/export/production/status", async (
    ProductionExportService export,
    CancellationToken cancellationToken) => Results.Ok(await export.InspectAsync(cancellationToken)));
app.MapGet("/api/export/production-package", async Task<IResult> (
    ProductionExportService export,
    CancellationToken cancellationToken) =>
{
    try
    {
        var package = await export.CreateAsync(allowWorkingCopy: false, cancellationToken);
        return Results.File(package.Content, "application/zip", package.FileName);
    }
    catch (ProductionExportBlockedException exception)
    {
        return Results.Conflict(new
        {
            error = exception.Message,
            readiness = exception.Readiness
        });
    }
});
app.MapGet("/api/export/working-package", async (
    ProductionExportService export,
    CancellationToken cancellationToken) =>
{
    var package = await export.CreateAsync(allowWorkingCopy: true, cancellationToken);
    return Results.File(package.Content, "application/zip", package.FileName);
});
app.MapPost("/api/projects/import", async Task<IResult> (
    HttpContext context,
    PortableProjectImportService imports,
    CancellationToken cancellationToken) =>
{
    if (!context.Request.HasFormContentType)
        return Results.BadRequest(new { error = "A multipart Framewright project package is required." });
    var form = await context.Request.ReadFormAsync(cancellationToken);
    var file = form.Files.GetFile("file");
    if (file is null) return Results.BadRequest(new { error = "The multipart field 'file' is required." });
    return ToHttpResult(await imports.ImportAsync(file, cancellationToken));
}).DisableAntiforgery();
app.MapGet("/api/export/audio/status", async (AudioMasteringService mastering, CancellationToken cancellationToken) => Results.Ok(await mastering.StatusAsync(cancellationToken)));
app.MapGet("/api/export/audio-mix", async Task<IResult> (AudioMasteringService mastering, CancellationToken cancellationToken) =>
{
    var result = await mastering.CreateAsync(cancellationToken);
    return result.Kind == RepositoryResultKind.Ok && result.Value is not null
        ? Results.File(result.Value.Content, "audio/wav", result.Value.FileName, enableRangeProcessing: false)
        : ToHttpResult(result);
});
// The finished film: each shot's best picture, the editorial mix, fades and
// soft captions, rendered as a durable job into the asset library.
app.MapGet("/api/export/film/status", async (FilmExportService films, CancellationToken cancellationToken) => Results.Ok(await films.StatusAsync(cancellationToken)));
app.MapPost("/api/export/film", async Task<IResult> (FilmExportRequest request, FilmExportService films, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var result = await films.EnqueueAsync(request, cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});
app.MapGet("/api/maintenance/status", async (BackupService backup, CancellationToken cancellationToken) => Results.Ok(await backup.StatusAsync(cancellationToken)));
app.MapGet("/api/maintenance/backup", async (BackupService backup, CancellationToken cancellationToken) => { var package = await backup.CreateAsync(cancellationToken); return Results.File(package.Content, "application/zip", package.FileName); });
app.MapGet("/api/maintenance/diagnostics", async Task<IResult> (
    HttpContext context,
    DiagnosticBundleService diagnostics,
    CancellationToken cancellationToken) =>
{
    if (!IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration))
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    var package = await diagnostics.CreateAsync(cancellationToken);
    return Results.File(package.Content, "application/zip", package.FileName);
});
// Browser WebMCP calls these narrow, project-scoped routes. They deliberately
// return domain failures as stable envelopes and never dispatch a provider.
app.MapGet("/api/webmcp/context", async (Guid? selectedShotId, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.ContextAsync(selectedShotId, cancellationToken)));
app.MapGet("/api/webmcp/scene-assets", async (string? search, int? offset, int? limit, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.SearchSceneAssetsAsync(search, offset ?? 0, limit ?? 10, cancellationToken)));
app.MapGet("/api/webmcp/images", async (string? search, int? offset, int? limit, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.SearchProjectImagesAsync(search, offset ?? 0, limit ?? 10, cancellationToken)));
app.MapGet("/api/scenes", async (SceneService scenes, CancellationToken cancellationToken)
    => Results.Ok(await scenes.ListAsync(cancellationToken)));
app.MapPost("/api/scenes", async Task<IResult> (CreateSceneRequest request, SceneService scenes, CancellationToken cancellationToken)
    => ToHttpResult(await scenes.CreateAsync(request, cancellationToken)));
app.MapGet("/api/scenes/{sceneId:guid}", async Task<IResult> (Guid sceneId, SceneService scenes, CancellationToken cancellationToken)
    => ToHttpResult(await scenes.GetAsync(sceneId, cancellationToken)));
app.MapPut("/api/scenes/{sceneId:guid}", async Task<IResult> (Guid sceneId, SaveSceneRequest request, SceneService scenes, CancellationToken cancellationToken)
    => ToHttpResult(await scenes.SaveAsync(sceneId, request, cancellationToken)));
app.MapGet("/api/scenes/{sceneId:guid}/shot-stills", async (
    Guid sceneId, SceneShotService sceneShots, CancellationToken cancellationToken)
    => Results.Ok(await sceneShots.ListAsync(sceneId, cancellationToken)));
app.MapGet("/api/shots/{shotId:guid}/scene-stills", async (
    Guid shotId, SceneShotService sceneShots, CancellationToken cancellationToken)
    => Results.Ok(await sceneShots.ListForShotAsync(shotId, cancellationToken)));
// What a render from one scene still would be told about its objects. Read
// only: it is derived from the still's frozen snapshot and starts no work.
app.MapGet("/api/scene-stills/{bindingId:guid}/blocking", async Task<IResult> (
    Guid bindingId, SceneBlockingService blocking, CancellationToken cancellationToken)
    => ToHttpResult(await blocking.DeriveAsync(bindingId, cancellationToken)));
// What each engine would receive from this still, and the drafts from the
// scene's other stills it can be rendered to match. Read only.
app.MapGet("/api/scene-stills/{bindingId:guid}/render-plan", async Task<IResult> (
    Guid bindingId, Guid? startCandidateId, SceneBlockoutRenderService blockout, CancellationToken cancellationToken)
    => ToHttpResult(await blockout.PlanAsync(bindingId, cancellationToken, startCandidateId)));
// Each end draft rendered to match a start draft, with the motion between
// their stills in words. Read only: a video is prepared separately.
app.MapGet("/api/shots/{shotId:guid}/blockout-pairs", async Task<IResult> (
    Guid shotId, SceneBlockoutRenderService blockout, CancellationToken cancellationToken)
    => ToHttpResult(await blockout.PairsAsync(shotId, cancellationToken)));
// Freezes a render from blockout for one engine. Nothing is sent to a
// provider until the manifest is dispatched.
app.MapPost("/api/scene-stills/{bindingId:guid}/render-from-blockout", async Task<IResult> (
    Guid bindingId, RenderFromBlockoutRequest request, SceneBlockoutRenderService blockout, CancellationToken cancellationToken)
    => ToHttpResult(await blockout.PrepareAsync(bindingId, request, cancellationToken)));
// Follow blockout motion: what it would send (read only), and its frozen
// video packet. Preparing may add a 24 fps copy of the take to the library;
// neither sends anything to a provider.
app.MapGet("/api/shots/{shotId:guid}/blockout-motion", async Task<IResult> (
    Guid shotId, Guid? startCandidateId, Guid? takeJobId, BlockoutMotionService motion, CancellationToken cancellationToken)
    => ToHttpResult(await motion.PlanAsync(shotId, startCandidateId, cancellationToken, takeJobId)));
// V01: plans for every registered video destination from the shot's pinned
// performance, from local data only, and the saved take and destination.
// Neither reading nor saving sends, uploads or queues anything.
app.MapGet("/api/shots/{shotId:guid}/video-plans", async Task<IResult> (
    Guid shotId, int expectedShotVersion, Guid? renderJobId, Guid? startCandidateId, VideoQuality? quality, VideoPlanningService planning, CancellationToken cancellationToken)
    => ToHttpResult(await planning.PlanAsync(shotId, expectedShotVersion, renderJobId, startCandidateId, quality ?? VideoQuality.Low, cancellationToken)));
app.MapGet("/api/shots/{shotId:guid}/video-choice", async Task<IResult> (
    Guid shotId, VideoPlanningService planning, CancellationToken cancellationToken)
    => ToHttpResult(await planning.ChoiceAsync(shotId, cancellationToken)));
app.MapPut("/api/shots/{shotId:guid}/video-choice", async Task<IResult> (
    Guid shotId, SaveShotVideoChoiceRequest request, VideoPlanningService planning, CancellationToken cancellationToken)
    => ToHttpResult(await planning.SaveChoiceAsync(shotId, request, cancellationToken)));
app.MapPost("/api/shots/{shotId:guid}/blockout-motion", async Task<IResult> (
    Guid shotId, PrepareBlockoutMotionRequest request, BlockoutMotionService motion, VideoPlanningService planning, CancellationToken cancellationToken) =>
{
    // V01a: a packet is frozen only from the H3 plan the artist reviewed. When
    // the panel names that plan, planning again must give the very same plan.
    if (request.PlanDigest is { Length: > 0 } reviewed)
    {
        var plans = await planning.PlanAsync(shotId, request.ExpectedShotVersion, request.GuideRenderJobId, request.FirstFrameCandidateId, request.Quality, cancellationToken);
        if (plans.Value is not { } current) return ToHttpResult(plans);
        var h3 = current.Plans.SingleOrDefault(plan => plan.ProfileId == ComfyUiBlockoutMotionAdapter.AdapterId);
        if (h3 is null || !string.Equals(h3.PlanDigest, reviewed, StringComparison.Ordinal))
            return Results.Conflict(new { error = "The H3 plan changed since you reviewed it. Review the plan again before preparing." });
    }
    return ToHttpResult(await motion.PrepareAsync(shotId, request, cancellationToken));
});
// V01a: the manual route. Export guide freezes the pinned take, stills,
// direction, timing and hashes under a return ID and downloads them as a
// folder; nothing is uploaded. Import take binds a returned file to that
// export, refuses a stale one and never makes it current.
app.MapPost("/api/shots/{shotId:guid}/video-guide-exports", async Task<IResult> (
    Guid shotId, ExportVideoGuideRequest request, VideoGuideExchangeService exchange, CancellationToken cancellationToken)
    => ToHttpResult(await exchange.ExportAsync(shotId, request, cancellationToken)));
app.MapGet("/api/shots/{shotId:guid}/video-guide-exports", async Task<IResult> (
    Guid shotId, VideoGuideExchangeService exchange, CancellationToken cancellationToken)
    => ToHttpResult(await exchange.ListAsync(shotId, cancellationToken)));
app.MapGet("/api/video-guide-exports/{returnId:guid}/download", async Task<IResult> (
    Guid returnId, VideoGuideExchangeService exchange, CancellationToken cancellationToken) =>
{
    var folder = await exchange.DownloadAsync(returnId, cancellationToken);
    return folder.Kind == RepositoryResultKind.Ok ? Results.File(folder.Value.Zip, "application/zip", folder.Value.FileName) : ToHttpResult(folder);
});
app.MapPost("/api/shots/{shotId:guid}/video-guide-exports/{returnId:guid}/takes", async Task<IResult> (
    HttpContext context, Guid shotId, Guid returnId, VideoGuideExchangeService exchange, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1")
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (!context.Request.HasFormContentType)
        return Results.BadRequest(new { error = "A multipart returned take is required." });
    var form = await context.Request.ReadFormAsync(cancellationToken);
    return ToHttpResult(await exchange.ImportAsync(shotId, returnId, form.Files.GetFile("file"), form["tool"], form["settings"], cancellationToken));
}).DisableAntiforgery();
// V01b: hosted video destinations, by profile id. Preparing freezes a packet
// and sends nothing; the consent view lists exactly what would be uploaded;
// Upload and generate records that approval and starts the job together, from
// the workstation only.
app.MapPost("/api/shots/{shotId:guid}/hosted-video/{profileId}", async Task<IResult> (
    Guid shotId, string profileId, PrepareHostedVideoRequest request, HostedVideoService hosted, CancellationToken cancellationToken)
    => ToHttpResult(await hosted.PrepareAsync(shotId, profileId, request, cancellationToken)));
app.MapGet("/api/manifests/{manifestId:guid}/hosted-consent", async Task<IResult> (
    Guid manifestId, HostedVideoService hosted, CancellationToken cancellationToken)
    => ToHttpResult(await hosted.ConsentAsync(manifestId, cancellationToken)));
app.MapPost("/api/manifests/{manifestId:guid}/hosted-generate", async Task<IResult> (
    Guid manifestId, HostedVideoGenerateRequest request, HttpContext context, HostedVideoService hosted, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var trustedLocal = IsTrustedLocalCaller(context.Connection.RemoteIpAddress, app.Configuration);
    if (!trustedLocal || context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    var result = await hosted.GenerateAsync(manifestId, request, cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});
app.MapGet("/api/shots/{shotId:guid}/hosted-takes", async Task<IResult> (
    Guid shotId, string? profileId, HostedVideoService hosted, CancellationToken cancellationToken)
    => ToHttpResult(await hosted.TakesAsync(shotId, profileId, cancellationToken)));
// V01b's Meta routes, kept as thin aliases of the hosted routes for Meta Muse Video 2.
app.MapPost("/api/shots/{shotId:guid}/muse-video", async Task<IResult> (
    Guid shotId, PrepareHostedVideoRequest request, HostedVideoService hosted, CancellationToken cancellationToken)
    => ToHttpResult(await hosted.PrepareAsync(shotId, MuseVideo2Profile.Id, request, cancellationToken)));
app.MapGet("/api/shots/{shotId:guid}/muse-takes", async Task<IResult> (
    Guid shotId, HostedVideoService hosted, CancellationToken cancellationToken)
    => ToHttpResult(await hosted.TakesAsync(shotId, MuseVideo2Profile.Id, cancellationToken)));
// V01a: what a frozen H3 follow packet would give H3, read offline.
app.MapGet("/api/shots/{shotId:guid}/video-manifests/{manifestId:guid}/h3-diagnostics", async Task<IResult> (
    Guid shotId, Guid manifestId, H3PacketDiagnosticsService diagnostics, CancellationToken cancellationToken)
    => ToHttpResult(await diagnostics.DiagnoseAsync(shotId, manifestId, cancellationToken)));
// New angle prepares a frozen packet on the target shot and sends nothing;
// Generate dispatches it through the ordinary preflight and queue.
app.MapPost("/api/shots/{shotId:guid}/new-angle", async Task<IResult> (
    Guid shotId, NewAngleRequest request, NewAngleService newAngles, CancellationToken cancellationToken)
    => ToHttpResult(await newAngles.PrepareAsync(shotId, request, cancellationToken)));
app.MapPost("/api/scenes/{sceneId:guid}/shot-stills", async Task<IResult> (
    Guid sceneId, HttpContext context, SceneShotService sceneShots, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1")
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (!context.Request.HasFormContentType)
        return Results.BadRequest(new { error = "A multipart scene still is required." });
    var form = await context.Request.ReadFormAsync(cancellationToken);
    var file = form.Files.GetFile("file");
    if (file is null) return Results.BadRequest(new { error = "The multipart field 'file' is required." });
    if (!Guid.TryParse(form["shotId"], out var shotId) ||
        !int.TryParse(form["expectedSceneVersion"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expectedSceneVersion) ||
        !int.TryParse(form["expectedShotVersion"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expectedShotVersion) ||
        !double.TryParse(form["startTime"], NumberStyles.Float, CultureInfo.InvariantCulture, out var startTime) ||
        !double.TryParse(form["endTime"], NumberStyles.Float, CultureInfo.InvariantCulture, out var endTime) ||
        !double.TryParse(form["stillTime"], NumberStyles.Float, CultureInfo.InvariantCulture, out var stillTime))
        return Results.BadRequest(new { error = "The scene, shot, and timing fields are invalid." });
    SceneCameraSummary? camera;
    try { camera = JsonSerializer.Deserialize<SceneCameraSummary>(form["camera"].ToString(), new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
    catch (JsonException) { camera = null; }
    if (camera is null) return Results.BadRequest(new { error = "A valid shot camera is required." });
    return ToHttpResult(await sceneShots.RenderStillAsync(
        sceneId, shotId, expectedSceneVersion, expectedShotVersion,
        camera, startTime, endTime, stillTime, file, cancellationToken));
}).DisableAntiforgery();
app.MapPost("/api/scenes/{sceneId:guid}/shot-renders", async Task<IResult> (
    Guid sceneId, PrepareSceneRenderRequest request, SceneRenderService sceneRenders, CancellationToken cancellationToken)
    => ToHttpResult(await sceneRenders.PrepareAsync(sceneId, request, cancellationToken)));
app.MapGet("/api/scene-renders/{jobId:guid}", async Task<IResult> (
    Guid jobId, SceneRenderService sceneRenders, CancellationToken cancellationToken)
    => ToHttpResult(await sceneRenders.GetAsync(jobId, cancellationToken)));
app.MapPost("/api/scene-renders/{jobId:guid}/frames/{frameIndex:int}", async Task<IResult> (
    Guid jobId, int frameIndex, HttpContext context, SceneRenderService sceneRenders, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1")
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (!context.Request.HasFormContentType)
        return Results.BadRequest(new { error = "A multipart scene frame is required." });
    var form = await context.Request.ReadFormAsync(cancellationToken);
    var file = form.Files.GetFile("file");
    return file is null
        ? Results.BadRequest(new { error = "The multipart field 'file' is required." })
        : ToHttpResult(await sceneRenders.UploadFrameAsync(jobId, frameIndex, file, cancellationToken));
}).DisableAntiforgery();
app.MapPost("/api/scene-renders/{jobId:guid}/complete", async Task<IResult> (
    Guid jobId, SceneRenderService sceneRenders, CancellationToken cancellationToken)
    => ToHttpResult(await sceneRenders.CompleteAsync(jobId, cancellationToken)));
app.MapGet("/api/scenes/{sceneId:guid}/annotations", async Task<IResult> (Guid sceneId, SceneDirectionService direction, CancellationToken cancellationToken)
    => ToHttpResult(await direction.ListAnnotationsAsync(sceneId, cancellationToken)));
app.MapPost("/api/scenes/{sceneId:guid}/annotations", async Task<IResult> (Guid sceneId, CreateSceneAnnotationRequest request, SceneDirectionService direction, CancellationToken cancellationToken)
    => ToHttpResult(await direction.AddAnnotationAsync(sceneId, request, cancellationToken)));
app.MapPost("/api/scene-annotations/{annotationId:guid}/resolve", async Task<IResult> (Guid annotationId, SceneDirectionService direction, CancellationToken cancellationToken)
    => ToHttpResult(await direction.ResolveAnnotationAsync(annotationId, cancellationToken)));
app.MapGet("/api/webmcp/director/scene-context", async (Guid sceneId, Guid? instanceId, Guid? referenceAssetId, bool? directorMode, double? time, SceneDirectionService direction, CancellationToken cancellationToken)
    => Results.Ok(await direction.ContextAsync(sceneId, instanceId, referenceAssetId, directorMode ?? false, time ?? 0, cancellationToken)));
app.MapPost("/api/webmcp/scene-proposals", async (CreateSceneProposalRequest request, SceneDirectionService direction, CancellationToken cancellationToken)
    => Results.Ok(await direction.ProposeAsync(request, cancellationToken)));
app.MapGet("/api/scenes/{sceneId:guid}/proposals", async Task<IResult> (Guid sceneId, SceneDirectionService direction, CancellationToken cancellationToken)
    => ToHttpResult(await direction.ListProposalsAsync(sceneId, cancellationToken)));
app.MapPost("/api/scene-proposals/{proposalId:guid}/accept", async Task<IResult> (Guid proposalId, SceneDirectionService direction, CancellationToken cancellationToken)
    => ToHttpResult(await direction.AcceptAsync(proposalId, cancellationToken)));
app.MapPost("/api/scene-proposals/{proposalId:guid}/reject", async Task<IResult> (Guid proposalId, SceneDirectionService direction, CancellationToken cancellationToken)
    => ToHttpResult(await direction.RejectAsync(proposalId, cancellationToken)));
app.MapPost("/api/scene-proposals/{proposalId:guid}/apply", async Task<IResult> (Guid proposalId, SceneDirectionService direction, CancellationToken cancellationToken)
    => ToHttpResult(await direction.ApplyAsync(proposalId, cancellationToken)));
app.MapGet("/api/models/generation/readiness", async (ModelGenerationService models, CancellationToken cancellationToken)
    => Results.Ok(await models.PreflightAsync(cancellationToken)));
app.MapPost("/api/models/generation", async Task<IResult> (
    CreateModelGenerationRequest request, ModelGenerationService models, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var queued = await models.EnqueueAsync(request, cancellationToken);
    if (queued.Kind == RepositoryResultKind.Ok && queued.Value is not null)
        await queue.QueueAsync(queued.Value.Id, cancellationToken);
    return ToHttpResult(queued);
});
// Preparing a derivative of a model already in the library: the same
// compiler and the same commissioning as generation, a different route, and a
// different question about what this workstation can do.
app.MapGet("/api/models/preparation/readiness", async (ModelGenerationService models, CancellationToken cancellationToken)
    => Results.Ok(await models.PreparationPreflightAsync(cancellationToken)));
app.MapPost("/api/models/preparation", async Task<IResult> (
    CreateModelPreparationRequest request, ModelGenerationService models, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var queued = await models.EnqueuePreparationAsync(request, cancellationToken);
    if (queued.Kind == RepositoryResultKind.Ok && queued.Value is not null)
        await queue.QueueAsync(queued.Value.Id, cancellationToken);
    return ToHttpResult(queued);
});
// The fixed views of the source and of the derivative, which is what the
// comparison is made of. Served from the job's own workspace rather than
// imported into the library: sixteen pictures of one decision are evidence,
// not assets somebody wants to browse.
app.MapGet("/api/jobs/{jobId:guid}/preparation-evidence", async Task<IResult> (
    Guid jobId, ModelGenerationService models, CancellationToken cancellationToken)
    => ToHttpResult(await models.PreparationEvidenceAsync(jobId, cancellationToken)));
// What a model is currently made of, part by part. A question rather than a
// job: it reads the model, measures it, and produces no asset.
app.MapGet("/api/assets/{assetId:guid}/surface-survey", async Task<IResult> (
    Guid assetId, ModelGenerationService models, CancellationToken cancellationToken)
    => ToHttpResult(await models.SurveyAsync(assetId, cancellationToken)));
app.MapGet("/api/models/rig/readiness", async (ModelGenerationService models, CancellationToken cancellationToken)
    => Results.Ok(await models.RigPreflightAsync(cancellationToken)));
app.MapPost("/api/models/rig", async Task<IResult> (
    CreateModelRigRequest request, ModelGenerationService models, GenerationJobSignal queue,
    CancellationToken cancellationToken) =>
{
    var queued = await models.EnqueueRigAsync(request, cancellationToken);
    if (queued.Kind == RepositoryResultKind.Ok && queued.Value is not null)
        await queue.QueueAsync(queued.Value.Id, cancellationToken);
    return ToHttpResult(queued);
});
app.MapGet("/api/models/cull/readiness", async (ModelGenerationService models, CancellationToken cancellationToken)
    => Results.Ok(await models.CullPreflightAsync(cancellationToken)));
app.MapPost("/api/models/cull", async Task<IResult> (
    CreateModelCullRequest request, ModelGenerationService models, GenerationJobSignal queue,
    CancellationToken cancellationToken) =>
{
    var queued = await models.EnqueueCullAsync(request, cancellationToken);
    if (queued.Kind == RepositoryResultKind.Ok && queued.Value is not null)
        await queue.QueueAsync(queued.Value.Id, cancellationToken);
    return ToHttpResult(queued);
});
app.MapGet("/api/models/compression/readiness", async (ModelGenerationService models, CancellationToken cancellationToken)
    => Results.Ok(await models.CompressionPreflightAsync(cancellationToken)));
app.MapPost("/api/models/compression", async Task<IResult> (
    CreateModelCompressionRequest request, ModelGenerationService models, GenerationJobSignal queue,
    CancellationToken cancellationToken) =>
{
    var queued = await models.EnqueueCompressionAsync(request, cancellationToken);
    if (queued.Kind == RepositoryResultKind.Ok && queued.Value is not null)
        await queue.QueueAsync(queued.Value.Id, cancellationToken);
    return ToHttpResult(queued);
});
app.MapGet("/api/models/surfacing/readiness", async (ModelGenerationService models, CancellationToken cancellationToken)
    => Results.Ok(await models.SurfacingPreflightAsync(cancellationToken)));
app.MapPost("/api/models/surfacing", async Task<IResult> (
    CreateModelSurfacingRequest request, ModelGenerationService models, GenerationJobSignal queue,
    CancellationToken cancellationToken) =>
{
    var queued = await models.EnqueueSurfacingAsync(request, cancellationToken);
    if (queued.Kind == RepositoryResultKind.Ok && queued.Value is not null)
        await queue.QueueAsync(queued.Value.Id, cancellationToken);
    return ToHttpResult(queued);
});
// Painting a large prop again in sections, from the picture linked to it. The
// route's own readiness, then the per-model answer -- linked picture, one
// material, long enough -- with its cost, both asked before anything is queued.
app.MapGet("/api/models/sections/readiness", async (ModelGenerationService models, CancellationToken cancellationToken)
    => Results.Ok(await models.SectionsPreflightAsync(cancellationToken)));
app.MapGet("/api/assets/{assetId:guid}/section-paint", async Task<IResult> (
    Guid assetId, ModelGenerationService models, CancellationToken cancellationToken)
    => ToHttpResult(await models.SectionPaintPlanAsync(assetId, cancellationToken)));
app.MapPost("/api/models/sections", async Task<IResult> (
    CreateModelSectionPaintRequest request, ModelGenerationService models, GenerationJobSignal queue,
    CancellationToken cancellationToken) =>
{
    var queued = await models.EnqueueSectionPaintAsync(request, cancellationToken);
    if (queued.Kind == RepositoryResultKind.Ok && queued.Value is not null)
        await queue.QueueAsync(queued.Value.Id, cancellationToken);
    return ToHttpResult(queued);
});

// Reached from the derivative as well as from the job, so a decision can be
// made the next day rather than only in the session that started the work.
app.MapGet("/api/assets/{assetId:guid}/preparation-evidence", async Task<IResult> (
    Guid assetId, ModelGenerationService models, CancellationToken cancellationToken)
    => ToHttpResult(await models.PreparationEvidenceForAssetAsync(assetId, cancellationToken)));
app.MapGet("/api/jobs/{jobId:guid}/frame-overlay/{surface}", async Task<IResult> (
    Guid jobId, string surface, ModelGenerationService models, CancellationToken cancellationToken) =>
    await models.FrameOverlayAsync(jobId, surface, cancellationToken) is { } file
        ? Results.File(file, "image/png") : Results.NotFound());
app.MapGet("/api/jobs/{jobId:guid}/preparation-views/{step:int}/{file}", async Task<IResult> (
    Guid jobId, int step, string file, ModelGenerationService models, CancellationToken cancellationToken) =>
{
    var found = await models.PreparationViewFileAsync(jobId, step, file, cancellationToken);
    if (found.Kind != RepositoryResultKind.Ok) return ToHttpResult(found);
    return Results.File(found.Value.Path, found.Value.ContentType);
});
// The gate nothing automatic may pass. Every compiler receipt says a person
// still has to look; this is where looking is written down.
app.MapPost("/api/assets/{assetId:guid}/preparation-acceptance", async Task<IResult> (
    Guid assetId, SetPreparationAcceptanceRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.SetPreparationAcceptanceAsync(assetId, request, cancellationToken)));
app.MapPost("/api/webmcp/scene-blockouts", async (ProposeSceneBlockoutRequest request, SceneBlockoutService blockouts, CancellationToken cancellationToken)
    => Results.Ok(await blockouts.ProposeAsync(request, cancellationToken)));
app.MapGet("/api/scene-blockouts", async Task<IResult> (Guid? referenceAssetId, SceneBlockoutService blockouts, CancellationToken cancellationToken)
    => ToHttpResult(await blockouts.ListAsync(referenceAssetId, cancellationToken)));
app.MapGet("/api/scene-blockouts/{planId:guid}", async Task<IResult> (Guid planId, SceneBlockoutService blockouts, CancellationToken cancellationToken)
    => ToHttpResult(await blockouts.GetAsync(planId, cancellationToken)));
app.MapPost("/api/scene-blockouts/{planId:guid}/reject", async Task<IResult> (Guid planId, SceneBlockoutService blockouts, CancellationToken cancellationToken)
    => ToHttpResult(await blockouts.RejectAsync(planId, cancellationToken)));
app.MapPost("/api/scene-blockouts/{planId:guid}/apply", async Task<IResult> (Guid planId, ApplySceneBlockoutRequest? request, SceneBlockoutService blockouts, SceneService scenes, CancellationToken cancellationToken)
    => ToHttpResult(await blockouts.ApplyAsync(planId, request ?? new ApplySceneBlockoutRequest(null), scenes, cancellationToken)));
app.MapGet("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/motion-sample", async Task<IResult> (
    Guid sceneId, Guid instanceId, double? time, SceneMotionService motion, CancellationToken cancellationToken)
    => ToHttpResult(await motion.SampleAsync(sceneId, instanceId, time ?? 0, cancellationToken)));
// Every object at one scene time as the viewport draws it: an ended clip holds
// its end rather than being refused, which the single-object sample keeps doing.
app.MapGet("/api/scenes/{sceneId:guid}/motion-evaluation", async Task<IResult> (
    Guid sceneId, double? time, SceneMotionService motion, CancellationToken cancellationToken)
    => ToHttpResult(await motion.EvaluateAsync(sceneId, time ?? 0, cancellationToken)));
// P02: an actor's performance. Reading writes nothing; only an explicit save
// or undo writes a revision, against the scene version and revision it read.
app.MapGet("/api/scenes/{sceneId:guid}/performances", async Task<IResult> (
    Guid sceneId, ScenePerformanceService performances, CancellationToken cancellationToken)
    => ToHttpResult(await performances.ListAsync(sceneId, cancellationToken)));
app.MapGet("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/performance", async Task<IResult> (
    Guid sceneId, Guid instanceId, ScenePerformanceService performances, CancellationToken cancellationToken)
    => ToHttpResult(await performances.GetAsync(sceneId, instanceId, cancellationToken)));
app.MapPut("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/performance", async Task<IResult> (
    Guid sceneId, Guid instanceId, SaveScenePerformanceRequest request, ScenePerformanceService performances, CancellationToken cancellationToken)
    => ToHttpResult(await performances.SaveAsync(sceneId, instanceId, request, ScenePerformanceService.ManualOrigin, cancellationToken)));
app.MapPost("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/performance/undo", async Task<IResult> (
    Guid sceneId, Guid instanceId, UndoScenePerformanceRequest request, ScenePerformanceService performances, CancellationToken cancellationToken)
    => ToHttpResult(await performances.UndoAsync(sceneId, instanceId, request, ScenePerformanceService.ManualOrigin, cancellationToken)));
// P05: bounded proposals for one actor and one frame range. Reading context and
// staging write no revision. Applying writes one, through the same save, and is
// reachable only from these artist routes: no MCP or WebMCP tool applies.
app.MapGet("/api/webmcp/director/performance-context", async (
    Guid sceneId, Guid instanceId, int? rangeStart, int? rangeEnd, double? time, ScenePerformanceProposalService proposals, CancellationToken cancellationToken)
    => Results.Ok(await proposals.ContextAsync(sceneId, instanceId, rangeStart, rangeEnd, time, cancellationToken)));
app.MapPost("/api/webmcp/performance-proposals", async (
    ProposePerformanceChangeRequest request, ScenePerformanceProposalService proposals, CancellationToken cancellationToken)
    => Results.Ok(await proposals.ProposeAsync(request, ScenePerformanceProposalService.WebMcpOrigin, cancellationToken)));
app.MapGet("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/performance/proposals", async Task<IResult> (
    Guid sceneId, Guid instanceId, ScenePerformanceProposalService proposals, CancellationToken cancellationToken)
    => ToHttpResult(await proposals.ListAsync(sceneId, instanceId, cancellationToken)));
app.MapPost("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/performance/proposals", async Task<IResult> (
    Guid sceneId, Guid instanceId, StagePerformanceProposalRequest request, ScenePerformanceProposalService proposals, CancellationToken cancellationToken)
    => ToHttpResult(await proposals.StageAsync(sceneId, instanceId, request, cancellationToken)));
app.MapPost("/api/performance-proposals/{proposalId:guid}/apply", async Task<IResult> (
    Guid proposalId, ScenePerformanceProposalService proposals, CancellationToken cancellationToken)
    => ToHttpResult(await proposals.ApplyAsync(proposalId, cancellationToken)));
app.MapPost("/api/performance-proposals/{proposalId:guid}/reject", async Task<IResult> (
    Guid proposalId, ScenePerformanceProposalService proposals, CancellationToken cancellationToken)
    => ToHttpResult(await proposals.RejectAsync(proposalId, cancellationToken)));
// P04: motion candidates. The browser sends ids and checked numbers; the
// libraries, request files and receipts stay on this machine.
app.MapGet("/api/motion-library", async Task<IResult> (MotionCandidateService candidates, CancellationToken cancellationToken)
    => Results.Ok(await candidates.OverviewAsync(cancellationToken)));
app.MapPost("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/motion-plan/check", async Task<IResult> (
    Guid sceneId, Guid instanceId, CheckMotionPlanRequest request, MotionCandidateService candidates, CancellationToken cancellationToken)
    => ToHttpResult(await candidates.CheckAsync(sceneId, instanceId, request, cancellationToken)));
app.MapGet("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/motion-candidates", async Task<IResult> (
    Guid sceneId, Guid instanceId, MotionCandidateService candidates, CancellationToken cancellationToken)
    => ToHttpResult(await candidates.ListAsync(sceneId, instanceId, cancellationToken)));
app.MapPost("/api/scenes/{sceneId:guid}/instances/{instanceId:guid}/motion-candidates", async Task<IResult> (
    Guid sceneId, Guid instanceId, CreateMotionCandidateRequest request, MotionCandidateService candidates, CancellationToken cancellationToken)
    => ToHttpResult(await candidates.CreateAsync(sceneId, instanceId, request, cancellationToken)));
app.MapGet("/api/motion-candidates/{attemptId:guid}", async Task<IResult> (
    Guid attemptId, MotionCandidateService candidates, CancellationToken cancellationToken)
    => ToHttpResult(await candidates.GetAsync(attemptId, cancellationToken)));
app.MapPost("/api/motion-candidates/{attemptId:guid}/decision", async Task<IResult> (
    Guid attemptId, DecideMotionCandidateRequest request, MotionCandidateService candidates, CancellationToken cancellationToken)
    => ToHttpResult(await candidates.DecideAsync(attemptId, request, cancellationToken)));
app.MapPost("/api/motion-candidates/{attemptId:guid}/use", async Task<IResult> (
    Guid attemptId, UseMotionCandidateRequest request, MotionCandidateService candidates, CancellationToken cancellationToken)
    => ToHttpResult(await candidates.UseAsync(attemptId, request, cancellationToken)));
// G02: an approved candidate as a game-engine motion package. The browser sends
// a clip name and event kinds; it is told package-relative paths and hashes,
// and downloads the folder as a zip. Shipping and its v1 bundles are separate.
app.MapGet("/api/motion-candidates/{attemptId:guid}/motion-packages", async Task<IResult> (
    Guid attemptId, MotionPackageExportService packages, CancellationToken cancellationToken)
    => ToHttpResult(await packages.ExportsAsync(attemptId, cancellationToken)));
app.MapPost("/api/motion-candidates/{attemptId:guid}/motion-packages", async Task<IResult> (
    Guid attemptId, CreateMotionPackageRequest request, MotionPackageExportService packages, CancellationToken cancellationToken)
    => ToHttpResult(await packages.CreateAsync(attemptId, request, cancellationToken)));
app.MapGet("/api/motion-packages/{exportId:guid}", async Task<IResult> (
    Guid exportId, MotionPackageExportService packages, CancellationToken cancellationToken)
    => ToHttpResult(await packages.GetAsync(exportId, cancellationToken)));
app.MapGet("/api/motion-packages/{exportId:guid}/download", async Task<IResult> (
    Guid exportId, MotionPackageExportService packages, CancellationToken cancellationToken) =>
{
    var folder = await packages.DownloadAsync(exportId, cancellationToken);
    return folder.Kind == RepositoryResultKind.Ok ? Results.File(folder.Value.Zip, "application/zip", folder.Value.FileName) : ToHttpResult(folder);
});
app.MapGet("/api/scenes/{sceneId:guid}/blockout", async Task<IResult> (Guid sceneId, SceneBlockoutService blockouts, CancellationToken cancellationToken)
    => ToHttpResult(await blockouts.ForSceneAsync(sceneId, cancellationToken)));
app.MapGet("/api/webmcp/director/context", async (Guid shotId, int? displayedVersion, bool? archivedPreview, bool? directorMode, string? tool, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.DirectorContextAsync(shotId, displayedVersion, archivedPreview ?? false, directorMode ?? false, tool, cancellationToken)));
app.MapGet("/api/webmcp/director/assets/{assetId:guid}/context", async (Guid assetId, string? contentHash, bool? directorMode, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.AssetDirectorAsync(assetId, contentHash, directorMode ?? false, false, null, cancellationToken)));
app.MapGet("/api/webmcp/director/assets/{assetId:guid}/observation", async (Guid assetId, string? contentHash, string? stateToken, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.AssetDirectorAsync(assetId, contentHash, false, true, stateToken, cancellationToken)));
app.MapGet("/api/webmcp/director/observation", async (Guid shotId, int? displayedVersion, bool? archivedPreview, string? stateToken, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.DirectorObservationAsync(shotId, displayedVersion, archivedPreview ?? false, stateToken, cancellationToken)));
app.MapGet("/api/webmcp/shots", async (int? offset, int? limit, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.ListShotsAsync(offset ?? 0, limit ?? 10, cancellationToken)));
app.MapGet("/api/webmcp/shots/{shotId:guid}", async (Guid shotId, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.ShotDetailsAsync(shotId, cancellationToken)));
app.MapGet("/api/webmcp/shots/{shotId:guid}/continuity", async (Guid shotId, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.ContinuityAsync(shotId, cancellationToken)));
app.MapPost("/api/webmcp/proposals", async (CreateShotRevisionProposalRequest request, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.ProposeAsync(request, cancellationToken)));
app.MapGet("/api/webmcp/proposals", async (Guid? shotId, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.ListProposalsAsync(shotId, cancellationToken)));
app.MapPut("/api/webmcp/proposals/{proposalId:guid}", async (Guid proposalId, EditShotRevisionProposalRequest request, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.EditAsync(proposalId, request, cancellationToken)));
app.MapPost("/api/webmcp/proposals/{proposalId:guid}/accept", async (Guid proposalId, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.AcceptAsync(proposalId, cancellationToken)));
app.MapPost("/api/webmcp/proposals/{proposalId:guid}/reject", async (Guid proposalId, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.RejectAsync(proposalId, cancellationToken)));
app.MapPost("/api/webmcp/proposals/{proposalId:guid}/apply", async (Guid proposalId, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.ApplyAsync(proposalId, cancellationToken)));
app.MapGet("/api/webmcp/jobs/{jobId:guid}", async (Guid jobId, WebMcpStoryboardService service, CancellationToken cancellationToken)
    => Results.Ok(await service.JobStatusAsync(jobId, cancellationToken)));
app.MapGet("/api/shots/{shotId:guid}/visual-audit", async Task<IResult> (
    Guid shotId, VisualConsistencyService visualConsistency, CancellationToken cancellationToken) =>
{
    var audit = await visualConsistency.GetCurrentAsync(shotId, cancellationToken);
    return audit is null ? Results.NoContent() : Results.Ok(audit);
});
app.MapPost("/api/shots/{shotId:guid}/visual-audit", async Task<IResult> (
    Guid shotId, RunVisualAuditRequest request, VisualConsistencyService visualConsistency, CancellationToken cancellationToken) =>
    ToHttpResult(await visualConsistency.RunAsync(shotId, request.Force, cancellationToken)));
app.MapPost("/api/shots/{shotId:guid}/visual-audits/{auditId:guid}/reconcile", async Task<IResult> (
    Guid shotId, Guid auditId, ReconcileVisualAuditRequest request, VisualConsistencyService visualConsistency, CancellationToken cancellationToken) =>
    ToHttpResult(await visualConsistency.ReconcileAsync(shotId, auditId, request, cancellationToken)));

app.MapPost("/api/references", async Task<IResult> (
    CreateReferenceRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.CreateReferenceAsync(request, cancellationToken)));

// The cross-project authority library. Imports are copies with provenance, never
// live links: editing a library authority must not change a frame already delivered
// in another production.
app.MapGet("/api/library", async (AuthorityLibraryService library, CancellationToken cancellationToken)
    => Results.Ok(await library.ListAsync(cancellationToken)));
app.MapGet("/api/library/{libraryId:guid}/versions", async (Guid libraryId, AuthorityLibraryService library, CancellationToken cancellationToken)
    => Results.Ok(await library.GetVersionsAsync(libraryId, cancellationToken)));
// Served from the library so previewing does not require the viewing project to
// already own a copy of the image.
app.MapGet("/api/library/{libraryId:guid}/versions/{version:int}/image", async Task<IResult> (
    Guid libraryId, int version, HttpContext context, AuthorityLibraryService library, CancellationToken cancellationToken) =>
{
    var resolved = await library.ResolveImageAsync(libraryId, version, cancellationToken);
    if (resolved is null) return Results.NotFound();
    context.Response.Headers.ETag = $"\"{resolved.Value.ContentHash}\"";
    context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
    return Results.File(resolved.Value.Path, resolved.Value.MimeType, enableRangeProcessing: true);
});
app.MapPost("/api/library/{libraryId:guid}/import", async Task<IResult> (
    Guid libraryId, AuthorityLibraryService library, CancellationToken cancellationToken)
    => ToHttpResult(await library.ImportAsync(libraryId, cancellationToken)));
app.MapDelete("/api/library/{libraryId:guid}", async Task<IResult> (
    Guid libraryId, AuthorityLibraryService library, CancellationToken cancellationToken) =>
{
    var result = await library.DeleteAsync(libraryId, cancellationToken);
    return result.Kind == RepositoryResultKind.Ok ? Results.NoContent() : ToHttpResult(result);
});
// Promote-up: most characters start inside one project and only prove reusable later.
app.MapPost("/api/references/{referenceId}/promote-to-library", async Task<IResult> (
    string referenceId, AuthorityLibraryService library, CancellationToken cancellationToken)
    => ToHttpResult(await library.PromoteAsync(referenceId, cancellationToken)));
// Appends the newer library version to this project's stack; never edits the
// imported version, so frozen manifests keep citing exactly what they rendered.
app.MapPost("/api/references/{referenceId}/pull-library-update", async Task<IResult> (
    string referenceId, AuthorityLibraryService library, CancellationToken cancellationToken)
    => ToHttpResult(await library.PullUpdateAsync(referenceId, cancellationToken)));
static IResult AuthorityResult<T>(RepositoryResult<T> result) => result.Kind switch
{
    RepositoryResultKind.NotFound => Results.NotFound(),
    RepositoryResultKind.Conflict => Results.Conflict(new { error = result.Error }),
    RepositoryResultKind.Invalid => Results.BadRequest(new { error = result.Error }),
    _ => Results.Ok(result.Value)
};

app.MapPut("/api/references/{referenceId}", async Task<IResult> (
    string referenceId, UpdateReferenceRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => AuthorityResult(await repository.UpdateReferenceAsync(referenceId, request, cancellationToken)));

app.MapDelete("/api/references/{referenceId}", async Task<IResult> (
    string referenceId, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var result = await repository.DeleteReferenceAsync(referenceId, cancellationToken);
    return result.Kind == RepositoryResultKind.Ok ? Results.NoContent() : AuthorityResult(result);
});

// Top of the stack is what ships, so promotion re-issues the chosen version at
// the top instead of moving a live marker.
app.MapPost("/api/references/{referenceId}/versions/{version:int}/promote", async Task<IResult> (
    string referenceId, int version, StudioRepository repository, CancellationToken cancellationToken)
    => AuthorityResult(await repository.PromoteReferenceVersionAsync(referenceId, version, cancellationToken)));

app.MapDelete("/api/references/{referenceId}/versions/{version:int}", async Task<IResult> (
    string referenceId, int version, StudioRepository repository, CancellationToken cancellationToken)
    => AuthorityResult(await repository.DeleteReferenceVersionAsync(referenceId, version, cancellationToken)));

app.MapGet("/api/references/{referenceId}/versions", async (
    string referenceId, StudioRepository repository, CancellationToken cancellationToken)
    => Results.Ok(await repository.GetReferenceVersionsAsync(referenceId, cancellationToken)));
app.MapPost("/api/references/{referenceId}/versions", async Task<IResult> (
    string referenceId, CreateReferenceVersionRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.CreateReferenceVersionAsync(referenceId, request, cancellationToken)));

app.MapPost("/api/shots", async Task<IResult> (
    CreateShotRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.CreateShotAsync(request, cancellationToken)));
// Remove a slot. Ratified evidence is refused unless the caller accepts the
// loss explicitly, which the board turns into a stronger confirmation.
app.MapDelete("/api/shots/{shotId:guid}", async Task<IResult> (
    Guid shotId, bool? acceptRatifiedLoss, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var result = await repository.DeleteShotAsync(shotId, acceptRatifiedLoss ?? false, cancellationToken);
    return result.Kind switch
    {
        RepositoryResultKind.NotFound => Results.NotFound(),
        RepositoryResultKind.Conflict => Results.Conflict(new { error = result.Error }),
        RepositoryResultKind.Invalid => Results.BadRequest(new { error = result.Error }),
        _ => Results.Ok(result.Value)
    };
});

app.MapPost("/api/shots/{shotId:guid}/duplicate", async Task<IResult> (
    Guid shotId, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var result = await repository.DuplicateShotAsync(shotId, cancellationToken);
    return result.Kind switch
    {
        RepositoryResultKind.NotFound => Results.NotFound(),
        RepositoryResultKind.Conflict => Results.Conflict(new { error = result.Error }),
        RepositoryResultKind.Invalid => Results.BadRequest(new { error = result.Error }),
        _ => Results.Ok(result.Value)
    };
});

app.MapPut("/api/shots/{shotId:guid}", async Task<IResult> (
    Guid shotId, UpdateShotRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.UpdateShotAsync(shotId, request, cancellationToken)));

app.MapPost("/api/assets/images", async Task<IResult> (
    HttpContext context, AssetStore assets, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1")
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }
    if (string.Equals(context.Request.ContentType, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
    {
        var names = context.Request.Query["fileName"];
        if (names.Count != 1 || string.IsNullOrWhiteSpace(names[0]))
            return Results.BadRequest(new { error = "An image file name is required." });
        return ToHttpResult(await assets.ImportUploadedImageAsync(context.Request.Body, names[0]!,
            context.Request.ContentLength, cancellationToken));
    }
    if (!context.Request.HasFormContentType) return Results.BadRequest(new { error = "Send a multipart image or image bytes with a file name." });
    var form = await context.Request.ReadFormAsync(cancellationToken);
    var file = form.Files.GetFile("file");
    if (file is null) return Results.BadRequest(new { error = "The multipart field 'file' is required." });
    return ToHttpResult(await assets.ImportImageAsync(file, cancellationToken));
}).DisableAntiforgery();

app.MapPost("/api/assets/models", async Task<IResult> (
    HttpContext context, AssetStore assets, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (!context.Request.HasFormContentType) return Results.BadRequest(new { error = "A multipart model upload is required." });
    var form = await context.Request.ReadFormAsync(cancellationToken);
    var file = form.Files.GetFile("file");
    if (file is null) return Results.BadRequest(new { error = "The multipart field 'file' is required." });
    // Optional: the image the model was made from, as an existing image's id
    // (referenceAssetId) or uploaded alongside it (referenceImage). Checked
    // before the model is stored, so a bad id never leaves an orphan model.
    Guid? referenceId = null;
    var referenceText = form["referenceAssetId"].ToString().Trim();
    var referenceImage = form.Files.GetFile("referenceImage");
    if (referenceText.Length > 0 && referenceImage is not null)
        return Results.BadRequest(new { error = "Send referenceAssetId or referenceImage, not both." });
    if (referenceText.Length > 0)
    {
        if (!Guid.TryParse(referenceText, out var parsed)) return Results.BadRequest(new { error = "referenceAssetId is not an asset id." });
        if (await assets.ReferenceProblemAsync(parsed, null, cancellationToken) is { } problem) return Results.BadRequest(new { error = problem });
        referenceId = parsed;
    }
    else if (referenceImage is not null)
    {
        var image = await assets.ImportImageAsync(referenceImage, cancellationToken);
        if (image.Kind != RepositoryResultKind.Ok) return ToHttpResult(image);
        referenceId = image.Value!.Id;
    }
    var model = await assets.ImportModelAsync(file, cancellationToken);
    if (model.Kind != RepositoryResultKind.Ok || referenceId is null) return ToHttpResult(model);
    return ToHttpResult(await assets.SetReferenceAsync(model.Value!.Id, referenceId, cancellationToken));
}).DisableAntiforgery();

// Link an asset to the image it was made from, or clear the link (null).
app.MapPut("/api/assets/{assetId:guid}/reference", async Task<IResult> (Guid assetId, SetAssetReferenceRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.SetReferenceAsync(assetId, request.ReferenceAssetId, cancellationToken)));

// Library changes as they are saved, for open pages to pick up without a
// reload: server-sent events named "asset", one JSON object each.
app.MapGet("/api/assets/events", async (HttpContext context, AssetEventHub hub) =>
{
    var aborted = context.RequestAborted;
    context.Response.Headers.ContentType = "text/event-stream";
    context.Response.Headers.CacheControl = "no-cache";
    using var subscription = hub.Subscribe();
    try
    {
        await context.Response.WriteAsync("retry: 3000\n\n", aborted);
        await context.Response.Body.FlushAsync(aborted);
        while (!aborted.IsCancellationRequested)
        {
            using var tick = CancellationTokenSource.CreateLinkedTokenSource(aborted);
            tick.CancelAfter(TimeSpan.FromSeconds(20));
            bool ready;
            try { ready = await subscription.Reader.WaitToReadAsync(tick.Token); }
            catch (OperationCanceledException) when (!aborted.IsCancellationRequested)
            {
                // Quiet for a while: a comment keeps proxies and the browser from giving up.
                await context.Response.WriteAsync(": keep-alive\n\n", aborted);
                await context.Response.Body.FlushAsync(aborted);
                continue;
            }
            if (!ready) break;
            while (subscription.Reader.TryRead(out var change))
                await context.Response.WriteAsync($"event: asset\ndata: {JsonSerializer.Serialize(change, AssetEventHub.Json)}\n\n", aborted);
            await context.Response.Body.FlushAsync(aborted);
        }
    }
    catch (OperationCanceledException) { }
});

app.MapGet("/api/assets/{assetId:guid}/model-profile", async Task<IResult> (
    Guid assetId, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.ModelProfileAsync(assetId, cancellationToken)));

// What the compiler says this model should cost at runtime, from its name and
// measured size. A question, not work: no Blender, no GPU, nothing queued, and
// it is answered whether or not the compiler's routes are commissioned.
app.MapGet("/api/assets/{assetId:guid}/triangle-budget", async Task<IResult> (
    Guid assetId, ModelGenerationService models, CancellationToken cancellationToken)
    => ToHttpResult(await models.TriangleBudgetAsync(assetId, cancellationToken)));

app.MapPost("/api/assets/{assetId:guid}/rig-pose", async Task<IResult> (
    Guid assetId, RigPoseRequest request, AssetStore assets, CancellationToken cancellationToken)
    => ToHttpResult(await assets.RigPoseAsync(assetId, request, cancellationToken)));

// Rig & Animate. Every one of these but the last only works something out: the
// same model and the same pose give the same answer, and nothing is kept.
app.MapGet("/api/characters", async (CharacterStudio characters, CancellationToken cancellationToken)
    => Results.Ok(await characters.ListAsync(cancellationToken)));
app.MapGet("/api/characters/motions/{id}", (string id) => ToHttpResult(CharacterStudio.BuiltIn(id)));
app.MapGet("/api/characters/{assetId:guid}", async Task<IResult> (
    Guid assetId, CharacterStudio characters, CancellationToken cancellationToken)
    => ToHttpResult(await characters.DetailAsync(assetId, cancellationToken)));
app.MapPost("/api/characters/{assetId:guid}/pose", async Task<IResult> (
    Guid assetId, CharacterPoseRequest request, CharacterStudio characters, CancellationToken cancellationToken)
    => ToHttpResult(await characters.PoseAsync(assetId, request, cancellationToken)));
app.MapPost("/api/characters/{assetId:guid}/frames", async Task<IResult> (
    Guid assetId, CharacterMotionSource source, CharacterStudio characters, CancellationToken cancellationToken)
    => ToHttpResult(await characters.FramesAsync(assetId, source, cancellationToken)));
app.MapPost("/api/characters/{assetId:guid}/measure", async Task<IResult> (
    Guid assetId, CharacterMotionSource source, CharacterStudio characters, CancellationToken cancellationToken)
    => ToHttpResult(await characters.MeasureAsync(assetId, source, cancellationToken)));
app.MapGet("/api/characters/{assetId:guid}/rig-check", async Task<IResult> (
    Guid assetId, CharacterStudio characters, CancellationToken cancellationToken)
    => ToHttpResult(await characters.CheckRigAsync(assetId, cancellationToken)));
app.MapPost("/api/characters/{assetId:guid}/picture", async Task<IResult> (
    Guid assetId, CharacterPictureRequest request, CharacterStudio characters, CancellationToken cancellationToken) =>
{
    var picture = await characters.PictureAsync(assetId, request, cancellationToken);
    return picture.Kind == RepositoryResultKind.Ok ? Results.Bytes(picture.Value!, "image/png") : ToHttpResult(picture);
});
// Rigging again starts compiler work, so it is asked for here by the artist and is not among the MCP tools.
app.MapPost("/api/characters/{assetId:guid}/repair", async Task<IResult> (
    Guid assetId, RepairCharacterRequest? request, CharacterStudio characters, ModelGenerationService models, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var plan = await characters.PlanRepairAsync(assetId, request, cancellationToken);
    if (plan is not { Kind: RepositoryResultKind.Ok, Value: { } repair }) return ToHttpResult(plan);
    var queued = await models.EnqueueRigAsync(new CreateModelRigRequest(repair.UnriggedAssetId, null), cancellationToken, repair);
    if (queued is { Kind: RepositoryResultKind.Ok, Value: { } job }) await queue.QueueAsync(job.Id, cancellationToken);
    return ToHttpResult(queued);
});
app.MapGet("/api/characters/{assetId:guid}/notes", async Task<IResult> (
    Guid assetId, CharacterStudio characters, CancellationToken cancellationToken)
    => ToHttpResult(await characters.NotesAsync(assetId, cancellationToken)));
app.MapPost("/api/characters/{assetId:guid}/notes", async Task<IResult> (
    Guid assetId, CharacterNoteRequest request, CharacterStudio characters, CancellationToken cancellationToken)
    => ToHttpResult(await characters.AddNoteAsync(assetId, request, byAssistant: false, cancellationToken)));
app.MapPost("/api/characters/{assetId:guid}/motions", async Task<IResult> (
    Guid assetId, SaveCharacterMotionRequest request, CharacterStudio characters, CancellationToken cancellationToken)
    => ToHttpResult(await characters.SaveAsync(assetId, request, CharacterStudio.MadeHere, cancellationToken)));

app.MapPost("/api/assets/media", async Task<IResult> (
    HttpContext context, AssetKind kind, AssetStore assets, CancellationToken cancellationToken) =>
{
    if (context.Request.Headers["X-Storyboard-Studio"] != "1") return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (kind is not (AssetKind.Audio or AssetKind.Video)) return Results.BadRequest(new { error = "Media kind must be Audio or Video." });
    if (!context.Request.HasFormContentType) return Results.BadRequest(new { error = "A multipart media upload is required." });
    var form = await context.Request.ReadFormAsync(cancellationToken); var file = form.Files.GetFile("file");
    if (file is null) return Results.BadRequest(new { error = "The multipart field 'file' is required." });
    return ToHttpResult(await assets.ImportMediaAsync(file, kind, cancellationToken));
}).DisableAntiforgery();

app.MapGet("/api/timeline/clips", async (TimelineService timeline, CancellationToken cancellationToken) => Results.Ok(await timeline.ListClipsAsync(cancellationToken)));
app.MapPost("/api/timeline/clips", async Task<IResult> (SaveTimelineClipRequest request, TimelineService timeline, CancellationToken cancellationToken) => ToHttpResult(await timeline.CreateClipAsync(request, cancellationToken)));
app.MapPut("/api/timeline/clips/{clipId:guid}", async Task<IResult> (Guid clipId, SaveTimelineClipRequest request, TimelineService timeline, CancellationToken cancellationToken) => ToHttpResult(await timeline.UpdateClipAsync(clipId, request, cancellationToken)));
app.MapDelete("/api/timeline/clips/{clipId:guid}", async Task<IResult> (Guid clipId, TimelineService timeline, CancellationToken cancellationToken) => await timeline.DeleteClipAsync(clipId, cancellationToken) ? Results.NoContent() : Results.NotFound());
app.MapGet("/api/voice-profiles", async (TimelineService timeline, CancellationToken cancellationToken) => Results.Ok(await timeline.ListVoiceProfilesAsync(cancellationToken)));
app.MapPost("/api/voice-profiles", async Task<IResult> (CreateVoiceProfileRequest request, TimelineService timeline, CancellationToken cancellationToken) => ToHttpResult(await timeline.CreateVoiceProfileAsync(request, cancellationToken)));
app.MapPost("/api/references/{referenceId}/voice-auditions", async Task<IResult> (
    string referenceId, DesignVoiceAuditionsRequest request,
    AudioGenerationJobService audioGeneration, GenerationJobSignal queue,
    CancellationToken cancellationToken) =>
{
    var result = await audioGeneration.EnqueueVoiceDesignAsync(referenceId, request, cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});
app.MapGet("/api/jobs/{jobId:guid}/voice-auditions", async Task<IResult> (
    Guid jobId, StudioDbContext db, CancellationToken cancellationToken) =>
{
    var resultJson = await db.Jobs.AsNoTracking()
        .Where(job => job.Id == jobId && job.WorkType == AudioGenerationJobService.VoiceDesignWorkType
            && job.State == JobState.Completed.ToString())
        .Select(job => job.ResultJson)
        .SingleOrDefaultAsync(cancellationToken);
    if (string.IsNullOrWhiteSpace(resultJson)) return Results.NotFound();
    try
    {
        return Results.Ok(JsonSerializer.Deserialize<IReadOnlyList<VoiceAuditionSummary>>(
            resultJson,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? []);
    }
    catch (JsonException)
    {
        return Results.Problem("The completed voice audition result packet is invalid.", statusCode: StatusCodes.Status500InternalServerError);
    }
});
app.MapGet("/api/voice/synthesis", (VoiceSynthesisService synthesis) => Results.Ok(synthesis.Status()));
app.MapPost("/api/timeline/clips/{clipId:guid}/synthesize", async Task<IResult> (
    Guid clipId, SynthesizeVoiceRequest request, AudioGenerationJobService audioGeneration,
    GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var result = await audioGeneration.EnqueueVoiceAsync(clipId, request, cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});

app.MapGet("/api/assets/{assetId:guid}/content", async Task<IResult> (
    Guid assetId, HttpContext context, AssetStore assets, CancellationToken cancellationToken) =>
{
    var asset = await assets.GetAsync(assetId, cancellationToken);
    if (asset is null) return Results.NotFound();
    var path = assets.ResolveContentPath(asset);
    if (!File.Exists(path)) return Results.Problem("The asset record exists but its content is unavailable.", statusCode: StatusCodes.Status410Gone);
    context.Response.Headers.ETag = $"\"{asset.ContentHash}\"";
    context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
    return Results.File(path, asset.MimeType, enableRangeProcessing: true);
});

app.MapGet("/api/assets/{assetId:guid}/animation-export", async Task<IResult> (
    Guid assetId, HttpRequest request, AssetStore assets, ICompilerGateway compiler,
    CancellationToken cancellationToken) =>
{
    var profile = await assets.ModelProfileAsync(assetId, cancellationToken);
    if (profile.Kind != RepositoryResultKind.Ok || profile.Value is null) return ToHttpResult(profile);
    var names = request.Query["clip"].Select(value => value ?? "").ToArray();
    var known = (profile.Value.Clips ?? []).Where(clip => clip.Supported).Select(clip => clip.Name).ToArray();
    if (names.Length != names.Distinct(StringComparer.Ordinal).Count()
        || names.Any(name => !known.Contains(name, StringComparer.Ordinal)))
        return Results.BadRequest(new { error = "Select distinct, supported animations from this model revision." });
    var asset = await assets.GetAsync(assetId, cancellationToken);
    if (asset is null) return Results.NotFound();
    var result = await compiler.ExportAnimationsAsync(
        assets.ResolveContentPath(asset), names, cancellationToken);
    if (result.Content is null)
        return Results.Problem(result.Error ?? "Animation export failed.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    return Results.File(result.Content, "model/gltf-binary", $"{assetId:N}-selected.glb");
});

app.MapGet("/api/assets/{assetId:guid}/review-notes", async (
    Guid assetId, StudioRepository repository, CancellationToken cancellationToken)
    => Results.Ok(await repository.GetAssetReviewNotesAsync(assetId, cancellationToken)));

app.MapPost("/api/assets/{assetId:guid}/review-notes", async Task<IResult> (
    Guid assetId, CreateAssetReviewNoteRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.AddAssetReviewNoteAsync(assetId, request, cancellationToken)));

app.MapPut("/api/asset-review-notes/{noteId:guid}/position", async Task<IResult> (
    Guid noteId, MoveCommentRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.MoveAssetReviewNoteAsync(noteId, request, cancellationToken)));

app.MapPost("/api/asset-review-notes/{noteId:guid}/resolve", async Task<IResult> (
    Guid noteId, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.ResolveAssetReviewNoteAsync(noteId, cancellationToken)));

app.MapPost("/api/shots/{shotId:guid}/comments", async Task<IResult> (
    Guid shotId, CreateCommentRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Body)) return TypedResults.BadRequest(new { error = "Comment text is required." });
    var result = await repository.AddCommentAsync(shotId, request, cancellationToken);
    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
});

app.MapPut("/api/comments/{commentId:guid}/position", async Task<IResult> (
    Guid commentId, MoveCommentRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
{
    if (!double.IsFinite(request.X) || !double.IsFinite(request.Y))
        return TypedResults.BadRequest(new { error = "Comment coordinates must be finite numbers." });
    var result = await repository.MoveCommentAsync(commentId, request, cancellationToken);
    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
});

app.MapPost("/api/comments/{commentId:guid}/resolve", async Task<IResult> (
    Guid commentId, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var result = await repository.ResolveCommentAsync(commentId, cancellationToken);
    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
});

app.MapGet("/api/shots/{shotId:guid}/versions", async (Guid shotId, StudioRepository repository, CancellationToken cancellationToken)
    => Results.Ok(await repository.GetVersionsAsync(shotId, cancellationToken)));
app.MapGet("/api/shots/{shotId:guid}/candidates", async (Guid shotId, StudioRepository repository, CancellationToken cancellationToken)
    => Results.Ok(await repository.GetCandidatesAsync(shotId, cancellationToken)));
app.MapPut("/api/shots/{shotId:guid}/video-endpoints", async Task<IResult> (
    Guid shotId, UpdateVideoEndpointsRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
    ToHttpResult(await repository.UpdateVideoEndpointsAsync(shotId, request, cancellationToken)));
// Endpoints for a deliberate camera move across one image (push in, truck,
// crane). The browser crops and uploads the windows; nothing is generated.
app.MapPost("/api/shots/{shotId:guid}/video-endpoints/camera-move", async Task<IResult> (
    Guid shotId, CameraMoveEndpointsRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
    ToHttpResult(await repository.CreateCameraMoveEndpointsAsync(shotId, request, cancellationToken)));

// Bin a draft that went nowhere. The live candidate and anything ratified are
// append-only evidence and are refused; this only removes discarded attempts.
app.MapDelete("/api/shots/{shotId:guid}/candidates/{candidateId:guid}", async Task<IResult> (
    Guid shotId, Guid candidateId, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var result = await repository.DeleteCandidateAsync(shotId, candidateId, cancellationToken);
    return result.Kind switch
    {
        RepositoryResultKind.NotFound => Results.NotFound(),
        RepositoryResultKind.Conflict => Results.Conflict(new { error = result.Error }),
        RepositoryResultKind.Invalid => Results.BadRequest(new { error = result.Error }),
        _ => Results.NoContent()
    };
});

// Choosing an earlier draft never rewrites history. It copies that exact image
// into a fresh working version and makes the copy the live head.
app.MapPost("/api/shots/{shotId:guid}/candidates/{candidateId:guid}/copy-forward", async Task<IResult> (
    Guid shotId, Guid candidateId, PromoteCandidateRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
    ToHttpResult(await repository.PromoteCandidateAsync(shotId, candidateId, request, cancellationToken)));

/// One-keystroke iteration: "do this differently". Records the direction against
/// the shot's brief, freezes a fresh manifest, and dispatches it — so the artist
/// types a sentence and a new candidate comes back, without touching the lab.
app.MapPost("/api/shots/{shotId:guid}/redirect", async Task<IResult> (
    Guid shotId, RedirectShotRequest request, StudioRepository repository,
    GenerationOrchestrator orchestrator, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var direction = (request.Direction ?? string.Empty).Trim();
    if (direction.Length is 0 or > 2_000) return Results.BadRequest(new { error = "A change note must contain 1 to 2,000 characters." });

    var adapterId = request.AdapterId ?? ComfyUiGenerationAdapter.AdapterId;
    var adapter = orchestrator.ListAdapters().SingleOrDefault(item => item.Id == adapterId);
    if (adapter is null || !adapter.Routes.Contains(GenerationRoute.FastDraft) || !adapter.Purposes.Contains(GenerationPurpose.Draft))
        return Results.BadRequest(new { error = "The selected adapter cannot generate a fast draft." });
    if (!adapter.CanDispatch)
        return Results.Conflict(new { error = adapter.Detail });

    var sketch = await repository.GetSketchAsync(shotId, cancellationToken);
    if (sketch is null) return Results.BadRequest(new { error = "This shot has no composition yet. Open the sketch lab once before iterating." });

    var shot = (await repository.GetSnapshotAsync(cancellationToken)).Shots.SingleOrDefault(x => x.Id == shotId);
    if (shot is null) return Results.NotFound();

    if (request.GuidanceAssetId is not null)
    {
        if (request.MarkupRevision is null) return Results.BadRequest(new { error = "The annotation guide is missing its markup revision." });
        var markup = await repository.GetFrameMarkupAsync(shotId, shot.Version, cancellationToken);
        if (markup is null || markup.Revision != request.MarkupRevision)
            return Results.Conflict(new { error = "The frame markup changed while the edit guide was being prepared. Try Send change again." });
    }

    // Keep only the latest direction so repeated passes do not stack notes forever.
    // This creates a manifest override; it never mutates the reusable sketch brief.
    const string marker = "\n\nREQUESTED CHANGE: ";
    var index = sketch.CreativeBrief.IndexOf(marker, StringComparison.Ordinal);
    var baseBrief = index >= 0 ? sketch.CreativeBrief[..index] : sketch.CreativeBrief;
    var creativeBrief = baseBrief + marker + direction;
    if (request.GuidanceAssetId is not null)
        creativeBrief += "\n\nFRAME EDIT GUIDE: The attached image is the current generated frame with temporary gold markup. Use the gold strokes only to locate the requested change. Do not reproduce, preserve, stylize, or bake any markup into the output.";
    else if (shot.CurrentAssetId is not null)
        creativeBrief += $"\n\nCURRENT FRAME EDIT: Use the attached current generated frame v{shot.Version} as the visual starting point. Preserve all content not named by the requested change; do not restart from the original sketch.";
    var prepared = await repository.PrepareManifestAsync(shotId, new PrepareGenerationManifestRequest(
        shot.Version, sketch.Revision, GenerationRoute.FastDraft, GenerationPurpose.Draft,
        request.GuidanceAssetId ?? shot.CurrentAssetId, creativeBrief, request.MarkupRevision), cancellationToken);
    if (prepared.Kind != RepositoryResultKind.Ok || prepared.Value is null)
        return Results.BadRequest(new { error = prepared.Error ?? "Could not freeze a manifest for this change." });

    var dispatched = await orchestrator.DispatchAsync(prepared.Value.Id, new DispatchManifestRequest(
        prepared.Value.ManifestHash, adapterId), cancellationToken);
    if (dispatched.Kind != RepositoryResultKind.Ok || dispatched.Value is null)
        return Results.Conflict(new { error = dispatched.Error ?? "Could not dispatch this change." });

    await queue.QueueAsync(dispatched.Value.Id, cancellationToken);
    return Results.Accepted($"/api/studio", dispatched.Value);
});

app.MapGet("/api/shots/{shotId:guid}/sketch", async Task<IResult> (
    Guid shotId, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var sketch = await repository.GetSketchAsync(shotId, cancellationToken);
    return sketch is null ? Results.NoContent() : Results.Ok(sketch);
});

app.MapPut("/api/shots/{shotId:guid}/sketch", async Task<IResult> (
    Guid shotId, SaveSketchRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
    ToHttpResult(await repository.SaveSketchAsync(shotId, request, cancellationToken)));
app.MapGet("/api/pose-presets", async (StudioRepository repository, CancellationToken cancellationToken)
    => Results.Ok(await repository.ListPosePresetsAsync(cancellationToken)));
app.MapPost("/api/pose-presets", async Task<IResult> (CreatePosePresetRequest request, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.CreatePosePresetAsync(request, cancellationToken)));
app.MapDelete("/api/pose-presets/{id:guid}", async Task<IResult> (Guid id, StudioRepository repository, CancellationToken cancellationToken)
    => ToHttpResult(await repository.DeletePosePresetAsync(id, cancellationToken)));

app.MapGet("/api/shots/{shotId:guid}/versions/{version:int}/markup", async Task<IResult> (
    Guid shotId, int version, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var markup = await repository.GetFrameMarkupAsync(shotId, version, cancellationToken);
    return markup is null ? Results.NoContent() : Results.Ok(markup);
});

app.MapPut("/api/shots/{shotId:guid}/versions/{version:int}/markup", async Task<IResult> (
    Guid shotId, int version, SaveFrameMarkupRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
    ToHttpResult(await repository.SaveFrameMarkupAsync(shotId, version, request, cancellationToken)));

app.MapGet("/api/shots/{shotId:guid}/manifests", async (
    Guid shotId, StudioRepository repository, CancellationToken cancellationToken)
    => Results.Ok(await repository.GetManifestsAsync(shotId, cancellationToken)));

app.MapPost("/api/shots/{shotId:guid}/manifests/prepare", async Task<IResult> (
    Guid shotId, PrepareGenerationManifestRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
    ToHttpResult(await repository.PrepareManifestAsync(shotId, request, cancellationToken)));

/// The normal artist-facing draft action. A saved composition is optional and
/// the selected adapter determines whether this is a fast local pass or a
/// precision pass through Codex/OpenAI.
app.MapPost("/api/shots/{shotId:guid}/generate-draft", async Task<IResult> (
    Guid shotId, GenerateDraftRequest request, StudioRepository repository,
    GenerationOrchestrator orchestrator, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var adapterId = request.AdapterId ?? ComfyUiGenerationAdapter.AdapterId;
    var adapter = orchestrator.ListAdapters().SingleOrDefault(item => item.Id == adapterId);
    var route = adapter?.Routes.Contains(GenerationRoute.FastDraft) == true
        ? GenerationRoute.FastDraft
        : adapter?.Routes.Contains(GenerationRoute.PrecisionDraft) == true
            ? GenerationRoute.PrecisionDraft
            : (GenerationRoute?)null;
    if (adapter is null || route is null || !adapter.Purposes.Contains(GenerationPurpose.Draft))
        return Results.BadRequest(new { error = "The selected adapter cannot generate an image draft." });
    if (!adapter.CanDispatch) return Results.Conflict(new { error = adapter.Detail });

    var sketch = await repository.GetSketchAsync(shotId, cancellationToken);
    var compositionAssetId = request.CompositionAssetId
        ?? (request.AllowSketchCompositionFallback ? sketch?.CompositionAssetId : null);
    var prepared = await repository.PrepareManifestAsync(shotId, new PrepareGenerationManifestRequest(
        request.ExpectedShotVersion,
        sketch?.Revision ?? 0,
        route.Value,
        GenerationPurpose.Draft,
        compositionAssetId,
        request.CreativeBriefOverride,
        request.MarkupRevision,
        request.AllowSketchCompositionFallback), cancellationToken);
    if (prepared.Kind != RepositoryResultKind.Ok || prepared.Value is null) return ToHttpResult(prepared);

    var dispatched = await orchestrator.DispatchAsync(prepared.Value.Id,
        new DispatchManifestRequest(prepared.Value.ManifestHash, adapterId), cancellationToken);
    if (dispatched.Kind != RepositoryResultKind.Ok || dispatched.Value is null) return ToHttpResult(dispatched);
    await queue.QueueAsync(dispatched.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{dispatched.Value.Id}", dispatched.Value);
});
app.MapPost("/api/shots/{shotId:guid}/video-manifests/prepare", async Task<IResult> (
    Guid shotId, PrepareVideoManifestRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
    ToHttpResult(await repository.PrepareVideoManifestAsync(shotId, request, cancellationToken)));

app.MapPost("/api/shots/{shotId:guid}/video-jobs/{jobId:guid}/promote", async Task<IResult> (
    Guid shotId, Guid jobId, PromoteVideoTakeRequest request, StudioRepository repository, BlockoutMotionService motion,
    GenerationOrchestrator orchestrator, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var prepared = await repository.PrepareVideoPromotionManifestAsync(shotId, jobId, request.ExpectedShotVersion, cancellationToken, motion.CastReferenceIdsAsync);
    if (prepared.Kind != RepositoryResultKind.Ok || prepared.Value is null) return ToHttpResult(prepared);
    var dispatched = await orchestrator.DispatchPromotionAsync(prepared.Value.Id,
        new DispatchManifestRequest(prepared.Value.ManifestHash, request.AdapterId), cancellationToken);
    if (dispatched.Kind != RepositoryResultKind.Ok || dispatched.Value is null) return ToHttpResult(dispatched);
    // Queueing an id that is already queued or running is harmless: the worker
    // runs only Queued jobs and holds a lease while it does.
    await queue.QueueAsync(dispatched.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{dispatched.Value.Id}", dispatched.Value);
});

app.MapPost("/api/manifests/{manifestId:guid}/dispatch", async Task<IResult> (
    Guid manifestId, DispatchManifestRequest request, GenerationOrchestrator orchestrator, GenerationJobSignal queue, CancellationToken cancellationToken) =>
{
    var result = await orchestrator.DispatchAsync(manifestId, request, cancellationToken);
    if (result.Kind != RepositoryResultKind.Ok || result.Value is null) return ToHttpResult(result);
    await queue.QueueAsync(result.Value.Id, cancellationToken);
    return Results.Accepted($"/api/jobs/{result.Value.Id}", result.Value);
});

app.MapPost("/api/shots/{shotId:guid}/ratify", async Task<IResult> (
    Guid shotId, RatifyRequest request, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var (shot, error) = await repository.RatifyAsync(shotId, request, cancellationToken);
    if (shot is not null) return TypedResults.Ok(shot);
    return error is null ? TypedResults.NotFound() : TypedResults.Conflict(new { error });
});

app.MapPost("/api/codex/assist", async (CodexAssistRequest request, IntegrationDiscoveryService discovery, StudioRepository repository, CancellationToken cancellationToken) =>
{
    var snapshot = await repository.GetSnapshotAsync(cancellationToken);
    return Results.Ok(await discovery.AskCodexAsync(request, snapshot, cancellationToken));
});

/// The project interview. Codex proposes an editable contract from four
/// plain-language answers; this endpoint writes nothing. Creating the project and
/// its starter authorities goes through the ordinary reviewed endpoints, so the
/// advise/ratify boundary holds here as it does everywhere else.
app.MapPost("/api/codex/project-interview", async Task<IResult> (
    ProjectInterviewRequest request, IntegrationDiscoveryService discovery, CancellationToken cancellationToken) =>
{
    var answers = new[] { request.Kind, request.Look, request.Cast, request.Locked };
    if (answers.All(string.IsNullOrWhiteSpace))
        return Results.BadRequest(new { error = "Answer at least one question so there is something to work from." });
    if (answers.Any(answer => (answer ?? string.Empty).Trim().Length > 600))
        return Results.BadRequest(new { error = "Keep each answer to 600 characters or fewer." });
    return Results.Ok(await discovery.ProposeProjectSetupAsync(request, cancellationToken));
});

app.MapPost("/api/codex/shot-intent", async Task<IResult> (SuggestShotIntentRequest request, IntegrationDiscoveryService discovery, StudioRepository repository, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Trim().Length > 5_000)
        return Results.BadRequest(new { error = "Describe the shot in 1 to 5,000 characters." });
    var snapshot = await repository.GetSnapshotAsync(cancellationToken);
    return Results.Ok(await discovery.SuggestShotIntentAsync(request, snapshot, cancellationToken));
});

app.MapPost("/api/shots/{shotId:guid}/codex/improve-generation-direction", async Task<IResult> (
    Guid shotId, ImproveGenerationDirectionRequest request, IntegrationDiscoveryService discovery, StudioRepository repository, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Direction) || request.Direction.Trim().Length > 2_500)
        return Results.BadRequest(new { error = "Write a generation direction between 1 and 2,500 characters." });
    var snapshot = await repository.GetSnapshotAsync(cancellationToken);
    if (!snapshot.Shots.Any(item => item.Id == shotId)) return Results.NotFound();
    return Results.Ok(await discovery.ImproveGenerationDirectionAsync(shotId, request, snapshot, cancellationToken));
});

// "/" and every client route reach index.html through this fallback, not the
// static file middleware above, so it needs the same no-cache rule. Without it
// a browser keeps an index.html that names the previous build's hashed assets
// and an updated studio opens as a blank page.
app.MapFallbackToFile("index.html", new StaticFileOptions { OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache" });

await StudioDatabaseInitializer.InitializeAsync(app.Services);
await app.RunAsync();

static bool IsTrustedLocalCaller(IPAddress? remoteAddress, IConfiguration configuration)
{
    if (remoteAddress is null || IPAddress.IsLoopback(remoteAddress)) return true;
    var normalized = remoteAddress.IsIPv4MappedToIPv6 ? remoteAddress.MapToIPv4() : remoteAddress;
    return configuration.GetSection("Studio:TrustedProxyAddresses").GetChildren()
        .Select(entry => entry.Value)
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .Any(value => IPAddress.TryParse(value, out var trusted) && normalized.Equals(trusted.IsIPv4MappedToIPv6 ? trusted.MapToIPv4() : trusted));
}

static IResult ToHttpResult<T>(RepositoryResult<T> result) => result.Kind switch
{
    RepositoryResultKind.Ok => Results.Ok(result.Value),
    RepositoryResultKind.NotFound => Results.NotFound(),
    RepositoryResultKind.Invalid => Results.BadRequest(new { error = result.Error }),
    RepositoryResultKind.Conflict => Results.Conflict(new { error = result.Error }),
    RepositoryResultKind.Unavailable => Results.Json(new { error = result.Error }, statusCode: StatusCodes.Status503ServiceUnavailable),
    _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
};

public partial class Program;
