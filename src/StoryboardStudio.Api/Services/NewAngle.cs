using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// The camera angle of a new view, as the multiple-angles LoRA learned it:
/// where the camera stands around the subject (eight steps of 45 degrees from
/// the front), how high (low, level, high, top), and how far (wide, medium,
/// close). Ninety-six views in all; every one is a sentence the LoRA knows.
/// </summary>
public static class NewAngle
{
    public const string LoraFile = "qwen-image-edit-2511-multiple-angles-lora.safetensors";
    public const string EnabledKey = "Integrations:ComfyUi:NewAngleEnabled";
    public const string WorkflowKey = "Integrations:ComfyUi:NewAngleWorkflowPath";
    public const string RouteName = "New angle";

    private static readonly string[] Azimuths =
    [
        "front view", "front-right quarter view", "right side view", "back-right quarter view",
        "back view", "back-left quarter view", "left side view", "front-left quarter view",
    ];

    /// <summary>Any whole number of degrees, snapped to the nearest 45 and
    /// brought into 0 to 315. Beyond a turn either way is refused.</summary>
    public static int? Snap(int rotate)
    {
        if (rotate is < -360 or > 720) return null;
        var snapped = (int)Math.Round(rotate / 45.0, MidpointRounding.AwayFromZero) * 45;
        return ((snapped % 360) + 360) % 360;
    }

    public static string Azimuth(int snappedRotate) => Azimuths[snappedRotate / 45];

    public static string Elevation(NewAngleTilt tilt) => tilt switch
    {
        NewAngleTilt.Low => "low-angle shot",
        NewAngleTilt.Level => "eye-level shot",
        NewAngleTilt.High => "elevated shot",
        NewAngleTilt.Top => "high-angle shot",
        _ => throw new ArgumentOutOfRangeException(nameof(tilt)),
    };

    public static string Distance(NewAngleZoom zoom) => zoom switch
    {
        NewAngleZoom.Wide => "wide shot",
        NewAngleZoom.Medium => "medium shot",
        NewAngleZoom.Close => "close-up",
        _ => throw new ArgumentOutOfRangeException(nameof(zoom)),
    };

    /// <summary>The LoRA's own prompt: its trigger, then azimuth, elevation, and distance.</summary>
    public static string Prompt(int snappedRotate, NewAngleTilt tilt, NewAngleZoom zoom)
        => $"<sks> {Azimuth(snappedRotate)} {Elevation(tilt)} {Distance(zoom)}";

    /// <summary>The same view in plain words, for the brief and for the artist.</summary>
    public static string Describe(int snappedRotate, NewAngleTilt tilt, NewAngleZoom zoom)
        => $"{Azimuth(snappedRotate)}, {Elevation(tilt)}, {Distance(zoom)}";

    /// <summary>What the frozen brief says about the turn. The engine sends
    /// only the LoRA's sentence; this is the packet's record for review.</summary>
    public static string Contract(int snappedRotate, NewAngleTilt tilt, NewAngleZoom zoom)
        => "NEW ANGLE CONTRACT:\n"
            + $"- See the attached picture from another place around its subject: {Describe(snappedRotate, tilt, zoom)}.\n"
            + "- Keep the same subject, identity, wardrobe, props, setting, light, and rendering; move only the camera.\n"
            + "- The result is a draft for review on this shot; the picture it came from is not changed.";
}

/// <summary>What a new-angle manifest freezes about its picture and view.</summary>
internal sealed record NewAngleSource(Guid SourceAssetId, int Rotate, NewAngleTilt Tilt, NewAngleZoom Zoom);

/// <summary>
/// Prepares a new angle as a frozen packet on the target shot. Nothing is
/// sent: the artist's Generate dispatches it, through the same preflight and
/// queue as every other draft, and the result lands as an unratified draft.
/// </summary>
public sealed class NewAngleService(StudioDbContext db, StudioRepository repository)
{
    public async Task<RepositoryResult<GenerationManifestSummary>> PrepareAsync(Guid shotId, NewAngleRequest request, CancellationToken cancellationToken)
    {
        if (NewAngle.Snap(request.Rotate) is not { } rotate)
            return RepositoryResult<GenerationManifestSummary>.Invalid("Rotate turns the camera at most one full circle either way, in steps of 45 degrees.");
        if (!Enum.IsDefined(request.Tilt) || !Enum.IsDefined(request.Zoom))
            return RepositoryResult<GenerationManifestSummary>.Invalid("Tilt is low, level, high, or top, and zoom is wide, medium, or close.");
        var source = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.SourceAssetId, cancellationToken);
        if (source is null) return RepositoryResult<GenerationManifestSummary>.Invalid("The picture to turn is not in this project.");
        if (source.Kind != nameof(AssetKind.Image))
            return RepositoryResult<GenerationManifestSummary>.Invalid("Only a picture can be seen from a new angle.");
        return await repository.PrepareManifestAsync(
            shotId,
            new PrepareGenerationManifestRequest(request.ExpectedShotVersion, 0, GenerationRoute.FastDraft, GenerationPurpose.NewAngle, source.Id, AllowSketchCompositionFallback: false),
            null,
            cancellationToken,
            new NewAngleSource(source.Id, rotate, request.Tilt, request.Zoom));
    }
}

/// <summary>
/// Sends one frozen new-angle packet to the artist's own ComfyUI: the picture,
/// and the LoRA's own sentence for the view. Off until the artist turns it on.
/// </summary>
public sealed class ComfyUiNewAngleAdapter(IHttpClientFactory clients, IConfiguration configuration, GenerationSettingsStore? settings = null, IComfyUiProgressSource? progress = null)
    : IGenerationAdapter, IRecoverableGenerationAdapter
{
    public const string AdapterId = "comfyui-new-angle";
    private bool Enabled => settings?.ComfyUiNewAngleEnabled ?? configuration.GetValue(NewAngle.EnabledKey, false);
    internal string? WorkflowPath => ComfyUi.ResolveWorkflowPath(configuration[NewAngle.WorkflowKey]);
    private Uri? Endpoint => Uri.TryCreate(settings?.ComfyUiEndpoint ?? configuration["Integrations:ComfyUi:Endpoint"], UriKind.Absolute, out var uri) ? uri : null;

    public GenerationAdapterSummary Describe()
    {
        var endpoint = Endpoint;
        var local = endpoint is not null && (endpoint.IsLoopback || configuration.GetValue("Integrations:ComfyUi:AllowRemote", false));
        var ready = Enabled && local && WorkflowPath is not null;
        var state = !Enabled ? "Protected" : ready ? "Ready" : "NeedsSetup";
        var detail = !Enabled ? $"New angle is off. Turn it on in Production setup once ComfyUI has {NewAngle.LoraFile} in ComfyUI/models/loras."
            : !local ? "The ComfyUI address must be on this computer, such as http://127.0.0.1:8188. Change it in Production setup."
            : WorkflowPath is null ? "New angle is on, but its workflow (new-angle.json) is missing from this installation."
            : "Ready. A new angle waits its turn in ComfyUI's queue and never interrupts other work.";
        return new(AdapterId, "ComfyUI new angle", "Local service", state, detail, ready,
            [GenerationRoute.FastDraft], [GenerationPurpose.NewAngle]);
    }

    public bool CanResume(string providerRequestId) => Guid.TryParse(providerRequestId, out _);

    public async Task<GenerationAdapterOutput> ExecuteAsync(GenerationExecutionContext context, CancellationToken cancellationToken)
    {
        var descriptor = Describe();
        if (!descriptor.CanDispatch) throw new GenerationDispatchException(descriptor.Detail);
        if (context.Composition is null || context.CompositionPath is null || string.IsNullOrWhiteSpace(context.NewAnglePrompt))
            throw new GenerationDispatchException("A new angle needs the picture and the view it was frozen with.");
        var endpoint = Endpoint!;
        var client = clients.CreateClient("comfyui-generation");

        // Already submitted: reconnect first, never "nothing was submitted".
        if (context.ExistingProviderRequestId is { Length: > 0 } existingPromptId)
        {
            await context.ReportAsync(40, "Reconnecting to the existing ComfyUI new angle", cancellationToken);
            await using var resumed = progress?.Watch(endpoint, ComfyUiWorkflowNodes.ClientIdFor(context.JobId), new Dictionary<string, ComfyUiNodeInfo>());
            resumed?.Track(existingPromptId);
            return await DownloadAsync(client, endpoint, existingPromptId, context, resumed, cancellationToken);
        }

        await ComfyUi.EnsureReachableAsync(client, endpoint, cancellationToken);
        var workflowPath = WorkflowPath!;
        if (new FileInfo(workflowPath).Length > ComfyUi.MaxWorkflowBytes)
            throw new GenerationDispatchException("The new-angle workflow exceeds the 5 MB safety limit.");
        var raw = await File.ReadAllTextAsync(workflowPath, cancellationToken);
        foreach (var token in new[] { "\"{{INPUT_IMAGE}}\"", "\"{{PROMPT}}\"" })
            if (!raw.Contains(token, StringComparison.Ordinal))
                throw new GenerationDispatchException($"The new-angle workflow is missing the {token.Trim('"')} placeholder.");
        var uploaded = await ComfyUi.UploadImageAsync(client, endpoint, context.CompositionPath, context.Composition.MimeType, context.Composition.OriginalFileName, cancellationToken);
        raw = raw.Replace("\"{{INPUT_IMAGE}}\"", JsonSerializer.Serialize(uploaded), StringComparison.Ordinal);
        // The LoRA learned one sentence form; the picture carries everything else.
        raw = raw.Replace("\"{{PROMPT}}\"", JsonSerializer.Serialize(context.NewAnglePrompt), StringComparison.Ordinal);
        var seed = BitConverter.ToUInt64(Convert.FromHexString(context.ManifestHash[..16]));
        raw = raw.Replace("\"{{SEED}}\"", seed.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        JsonNode? workflow;
        try { workflow = JsonNode.Parse(raw); }
        catch (JsonException ex) { throw new GenerationDispatchException("The new-angle workflow is not valid JSON once its picture is bound.", false, null, ex); }

        var clientId = ComfyUiWorkflowNodes.ClientIdFor(context.JobId);
        await using var watch = progress?.Watch(endpoint, clientId, ComfyUiWorkflowNodes.Map(workflow));
        using var submit = await client.PostAsJsonAsync(new Uri(endpoint, "/prompt"), new { prompt = workflow, client_id = clientId }, cancellationToken);
        var requestId = submit.Headers.TryGetValues("x-request-id", out var requestIds) ? requestIds.FirstOrDefault() : null;
        var submitBody = await ComfyUi.ReadControlJsonAsync(
            submit.Content, "The ComfyUI submission response exceeded the 5 MB safety limit.", true, requestId, cancellationToken);
        if (!submit.IsSuccessStatusCode) throw new GenerationDispatchException(ComfyUiRejection.Describe((int)submit.StatusCode, submitBody, "new angle"), true, requestId);
        string promptId;
        try { using var json = JsonDocument.Parse(submitBody); promptId = json.RootElement.GetProperty("prompt_id").GetString() ?? throw new JsonException(); }
        catch (Exception ex) { throw new GenerationDispatchException("ComfyUI did not return a prompt id.", true, requestId, ex); }

        // Persist the provider id before polling, so a restart reconnects to
        // this prompt instead of sending the picture again.
        watch?.Track(promptId);
        await context.ReportSubmittedAsync(38, "Submitted to ComfyUI", promptId, cancellationToken);
        return await DownloadAsync(client, endpoint, promptId, context, watch, cancellationToken);
    }

    private async Task<GenerationAdapterOutput> DownloadAsync(
        HttpClient client, Uri endpoint, string promptId, GenerationExecutionContext context, IComfyUiProgressWatch? watch, CancellationToken cancellationToken)
    {
        var file = await ComfyUiPolling.AwaitOutputAsync(
            client, endpoint, promptId, context, configuration,
            configuration.GetValue("Integrations:ComfyUi:ImageTimeoutMinutes", 45),
            ComfyUiGenerationAdapter.TryFindImage, "image", promptId, cancellationToken, watch);
        var view = new Uri(endpoint, $"/view?filename={Uri.EscapeDataString(file.FileName)}&subfolder={Uri.EscapeDataString(file.Subfolder)}&type={Uri.EscapeDataString(file.Type)}");
        using var image = await client.GetAsync(view, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!image.IsSuccessStatusCode) throw new GenerationDispatchException("ComfyUI finished the new angle, but its picture could not be downloaded.", true, promptId);
        var buffered = await BoundedContentBuffer.CopyToTemporaryFileAsync(
            image.Content, AssetStore.MaxImageBytes,
            "The ComfyUI new angle exceeded the local 25 MB safety limit.", promptId,
            cancellationToken);
        var mime = image.Content.Headers.ContentType?.MediaType ?? (Path.GetExtension(file.FileName).Equals(".jpg", StringComparison.OrdinalIgnoreCase) ? "image/jpeg" : "image/png");
        return new(buffered, file.FileName, mime, true, promptId);
    }
}
