using System.Buffers.Binary;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>What Cut out can do for one picture, and why not when it cannot.</summary>
/// <param name="State">Ready, Off, NeedsSetup, Missing (ComfyUI lacks a node or the
/// model), Unknown (ComfyUI did not answer), or NotAPicture.</param>
public sealed record ImageCutoutReadiness(
    Guid AssetId,
    bool CanCutOut,
    string State,
    string Detail,
    string? Model,
    IReadOnlyList<string> MissingNodes,
    IReadOnlyList<ComfyUiMissingModel> MissingModels);

/// <summary>
/// Cut out: one library picture through ComfyUI's own background removal
/// (<c>RemoveBackground</c> with BiRefNet), returned as the same picture with a
/// transparent background. Off until the artist turns it on in Production
/// setup. It makes no new picture of a shot, so it carries the Cutout purpose
/// and no engine picker lists it.
/// </summary>
public sealed class ComfyUiCutoutAdapter(IHttpClientFactory clients, IConfiguration configuration, GenerationSettingsStore? settings = null, IComfyUiProgressSource? progress = null)
    : IGenerationAdapter, IRecoverableGenerationAdapter
{
    public const string AdapterId = "comfyui-cutout";
    public const string WorkflowKey = "Integrations:ComfyUi:CutoutWorkflowPath";
    public const string RouteName = "Cut out";
    private bool Enabled => settings?.ComfyUiCutoutEnabled ?? configuration.GetValue(GenerationSettingsStore.ComfyUiCutoutKey, false);
    internal string? WorkflowPath => ComfyUi.ResolveWorkflowPath(configuration[WorkflowKey]);
    internal Uri? Endpoint => Uri.TryCreate(settings?.ComfyUiEndpoint ?? configuration["Integrations:ComfyUi:Endpoint"], UriKind.Absolute, out var uri) ? uri : null;

    public GenerationAdapterSummary Describe()
    {
        var endpoint = Endpoint;
        var local = endpoint is not null && (endpoint.IsLoopback || configuration.GetValue("Integrations:ComfyUi:AllowRemote", false));
        var ready = Enabled && local && WorkflowPath is not null;
        var state = !Enabled ? "Protected" : ready ? "Ready" : "NeedsSetup";
        var detail = !Enabled ? "Cut out is off. Turn it on in Production setup once ComfyUI has birefnet.safetensors in ComfyUI/models/background_removal."
            : !local ? "The ComfyUI address must be on this computer, such as http://127.0.0.1:8188. Change it in Production setup."
            : WorkflowPath is null ? "Cut out is on, but its workflow (cutout.json) is missing from this installation."
            : "Ready. A cut out waits its turn in ComfyUI's queue and never interrupts other work.";
        return new(AdapterId, "ComfyUI cut out", "Local service", state, detail, ready,
            [GenerationRoute.FastDraft], [GenerationPurpose.Cutout]);
    }

    public bool CanResume(string providerRequestId) => Guid.TryParse(providerRequestId, out _);

    /// <summary>The background removal model the workflow file selects.</summary>
    internal string? Model()
    {
        if (WorkflowPath is not { } path) return null;
        try
        {
            var raw = File.ReadAllText(path).Replace("\"{{INPUT_IMAGE}}\"", "\"x\"", StringComparison.Ordinal);
            foreach (var node in JsonNode.Parse(raw)?.AsObject() ?? [])
                if (node.Value?["class_type"]?.GetValue<string>() == "LoadBackgroundRemovalModel")
                    return node.Value["inputs"]?["bg_removal_name"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException) { }
        return null;
    }

    public async Task<GenerationAdapterOutput> ExecuteAsync(GenerationExecutionContext context, CancellationToken cancellationToken)
    {
        var descriptor = Describe();
        if (!descriptor.CanDispatch) throw new GenerationDispatchException(descriptor.Detail);
        if (context.Composition is null || context.CompositionPath is null)
            throw new GenerationDispatchException("A cut out needs the picture it was frozen with.");
        var endpoint = Endpoint!;
        var client = clients.CreateClient("comfyui-generation");

        // Already submitted: reconnect first, never "nothing was submitted".
        if (context.ExistingProviderRequestId is { Length: > 0 } existingPromptId)
        {
            await context.ReportAsync(40, "Reconnecting to the existing ComfyUI cut out", cancellationToken);
            await using var resumed = progress?.Watch(endpoint, ComfyUiWorkflowNodes.ClientIdFor(context.JobId), new Dictionary<string, ComfyUiNodeInfo>());
            resumed?.Track(existingPromptId);
            return await DownloadAsync(client, endpoint, existingPromptId, context, resumed, cancellationToken);
        }

        await ComfyUi.EnsureReachableAsync(client, endpoint, cancellationToken);
        var workflowPath = WorkflowPath!;
        if (new FileInfo(workflowPath).Length > ComfyUi.MaxWorkflowBytes)
            throw new GenerationDispatchException("The cut-out workflow exceeds the 5 MB safety limit.");
        var raw = await File.ReadAllTextAsync(workflowPath, cancellationToken);
        if (!raw.Contains("\"{{INPUT_IMAGE}}\"", StringComparison.Ordinal))
            throw new GenerationDispatchException("The cut-out workflow is missing the {{INPUT_IMAGE}} placeholder for its picture.");
        var uploaded = await ComfyUi.UploadImageAsync(client, endpoint, context.CompositionPath, context.Composition.MimeType, context.Composition.OriginalFileName, cancellationToken);
        raw = raw.Replace("\"{{INPUT_IMAGE}}\"", JsonSerializer.Serialize(uploaded), StringComparison.Ordinal);
        JsonNode? workflow;
        try { workflow = JsonNode.Parse(raw); }
        catch (JsonException ex) { throw new GenerationDispatchException("The cut-out workflow is not valid JSON once its picture is bound.", false, null, ex); }

        // Join whatever queue exists and wait our turn; nothing else is touched.
        var clientId = ComfyUiWorkflowNodes.ClientIdFor(context.JobId);
        await using var watch = progress?.Watch(endpoint, clientId, ComfyUiWorkflowNodes.Map(workflow));
        using var submit = await client.PostAsJsonAsync(new Uri(endpoint, "/prompt"), new { prompt = workflow, client_id = clientId }, cancellationToken);
        var requestId = submit.Headers.TryGetValues("x-request-id", out var requestIds) ? requestIds.FirstOrDefault() : null;
        var submitBody = await ComfyUi.ReadControlJsonAsync(
            submit.Content, "The ComfyUI submission response exceeded the 5 MB safety limit.", true, requestId, cancellationToken);
        if (!submit.IsSuccessStatusCode) throw new GenerationDispatchException(ComfyUiRejection.Describe((int)submit.StatusCode, submitBody, "cut out"), true, requestId);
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
        if (!image.IsSuccessStatusCode) throw new GenerationDispatchException("ComfyUI finished the cut out, but its picture could not be downloaded.", true, promptId);
        var buffered = await BoundedContentBuffer.CopyToTemporaryFileAsync(
            image.Content, AssetStore.MaxImageBytes,
            "The ComfyUI cut out exceeded the local 25 MB safety limit.", promptId,
            cancellationToken);
        // A cut out is only a cut out if it can be seen through, and it is the
        // same picture: anything else is refused here, before it reaches Assets.
        var problem = await CutoutPng.ProblemAsync(buffered, context.Composition!.Width, context.Composition.Height, cancellationToken);
        if (problem is not null)
        {
            await buffered.DisposeAsync();
            throw new GenerationDispatchException(problem, true, promptId);
        }
        buffered.Position = 0;
        return new(buffered, Path.ChangeExtension(file.FileName, ".png"), "image/png", true, promptId);
    }
}

/// <summary>Reads only a PNG's header and chunk list: enough to tell whether it
/// can hold transparency and how big it is, without decoding a pixel.</summary>
internal static class CutoutPng
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];

    public static async Task<string?> ProblemAsync(Stream stream, int? width, int? height, CancellationToken cancellationToken)
    {
        stream.Position = 0;
        var head = new byte[33];
        if (await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken) < head.Length
            || !head.AsSpan(0, 8).SequenceEqual(Signature) || !head.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            return "ComfyUI returned something other than a PNG, so it cannot hold a transparent background. The cut-out workflow must end in Save Image.";
        var outWidth = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(16, 4));
        var outHeight = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(20, 4));
        var colourType = head[25];
        var alpha = colourType is 4 or 6 || await HasTransparencyChunkAsync(stream, cancellationToken);
        if (!alpha)
            return "ComfyUI returned the picture without transparency, so nothing was cut out. The cut-out workflow must join its mask with Join Image with Alpha before saving.";
        if (width is > 0 && height is > 0 && (outWidth != width || outHeight != height))
            return $"ComfyUI returned a {outWidth} × {outHeight} picture for a {width} × {height} one. A cut out keeps the picture's size, so it was not saved.";
        return null;
    }

    private static async Task<bool> HasTransparencyChunkAsync(Stream stream, CancellationToken cancellationToken)
    {
        stream.Position = 8;
        var header = new byte[8];
        while (await stream.ReadAtLeastAsync(header, 8, throwOnEndOfStream: false, cancellationToken) == 8)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(0, 4));
            var type = header.AsSpan(4, 4);
            if (type.SequenceEqual("tRNS"u8)) return true;
            if (type.SequenceEqual("IDAT"u8) || type.SequenceEqual("IEND"u8) || length > int.MaxValue - 4) return false;
            stream.Seek(length + 4L, SeekOrigin.Current);
        }
        return false;
    }
}

/// <summary>
/// Cut out for the artist: what it can do for a picture, and the queued job
/// that makes the cut out. The click is the only thing that sends a picture
/// to ComfyUI. The result is a new revision of the same picture: the one it
/// was cut from stays in the stack, unchanged.
/// </summary>
public sealed class ImageCutoutService(
    IEnumerable<IGenerationAdapter> adapters,
    AssetStore assets,
    ComfyUiInstallCheck installCheck,
    AssetImageGenerationService generation)
{
    private ComfyUiCutoutAdapter? Adapter => adapters.OfType<ComfyUiCutoutAdapter>().SingleOrDefault();

    public async Task<RepositoryResult<ImageCutoutReadiness>> ReadinessAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await assets.GetAsync(assetId, cancellationToken);
        if (asset is null) return RepositoryResult<ImageCutoutReadiness>.NotFound();
        return RepositoryResult<ImageCutoutReadiness>.Ok(await ReadinessAsync(asset, cancellationToken));
    }

    private async Task<ImageCutoutReadiness> ReadinessAsync(AssetRecord asset, CancellationToken cancellationToken)
    {
        var adapter = Adapter;
        var model = adapter?.Model();
        if (asset.Kind != nameof(AssetKind.Image))
            return new(asset.Id, false, "NotAPicture", $"Cut out works on pictures. This is a {asset.Kind.ToLowerInvariant()}.", model, [], []);
        if (adapter is null)
            return new(asset.Id, false, "NeedsSetup", "Cut out is not installed in this build.", model, [], []);
        var descriptor = adapter.Describe();
        if (!descriptor.CanDispatch)
            return new(asset.Id, false, descriptor.State == "Protected" ? "Off" : "NeedsSetup", descriptor.Detail, model, [], []);
        // ComfyUI's own lists say whether the nodes and the model are there.
        var check = await installCheck.CheckFileAsync(adapter.Endpoint!, adapter.WorkflowPath!, ComfyUiCutoutAdapter.RouteName, "Image", cancellationToken);
        return check.State switch
        {
            "Ready" => new(asset.Id, true, "Ready",
                $"ComfyUI has {model ?? "the background removal model"}. Cut out makes a new revision of this picture with a transparent background; this version stays in the stack.",
                model, [], []),
            "Missing" => new(asset.Id, false, "Missing", $"ComfyUI cannot cut out yet: {check.Detail} Install it, then check again.", model, check.MissingNodes, check.MissingModels),
            "Mismatch" => new(asset.Id, false, "NeedsSetup", $"ComfyUI cannot cut out with this workflow: {check.Detail}", model, [], []),
            _ => new(asset.Id, false, "Unknown", $"ComfyUI did not answer at {adapter.Endpoint}. Start ComfyUI, then check again.", model, [], []),
        };
    }

    public async Task<RepositoryResult<JobSummary>> EnqueueAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await assets.GetAsync(assetId, cancellationToken);
        if (asset is null) return RepositoryResult<JobSummary>.NotFound();
        var readiness = await ReadinessAsync(asset, cancellationToken);
        if (readiness.State == "NotAPicture") return RepositoryResult<JobSummary>.Invalid(readiness.Detail);
        if (!readiness.CanCutOut) return RepositoryResult<JobSummary>.Conflict(readiness.Detail);
        // The brief is the lineage the revision carries: which version, which
        // bytes, and which model. The packet freezes the same bytes by hash.
        var brief = $"Cut out of v{asset.RevisionNumber ?? 1} ({asset.ContentHash[..Math.Min(12, asset.ContentHash.Length)]}): background removed by ComfyUI with {readiness.Model ?? "its background removal model"}.";
        var name = (string.IsNullOrWhiteSpace(asset.DisplayName) ? Path.GetFileNameWithoutExtension(asset.OriginalFileName) : asset.DisplayName).Trim();
        if (name.Length is 0) name = "Picture";
        if (name.Length > 120) name = name[..120];
        return await generation.EnqueueCutoutAsync(asset.Id, name, brief, cancellationToken);
    }
}
