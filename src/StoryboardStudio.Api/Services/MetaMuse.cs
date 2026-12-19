using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using StoryboardStudio.Core;

namespace StoryboardStudio.Api.Services;

/// <summary>
/// V01b · Meta Muse Video 2, the first hosted video destination. It edits the
/// shot's pinned blockout take: the guide is <c>@Video1</c>, the start frame
/// (the look) <c>@Image1</c> and one cast picture <c>@Image2</c>. Off by
/// default, paid, and gated twice: a Production setup switch plus a saved Meta
/// key make it preparable, and nothing is uploaded until the artist approves
/// the exact files and estimate with Upload and generate. Everything that
/// gate, the job and the import guarantee is shared by every hosted
/// destination (<see cref="HostedVideoAdapter"/>, <see cref="HostedVideoService"/>);
/// this file holds only Meta's words, prompt and protocol.
///
/// The protocol below (files upload, <c>POST /v1/videos</c>, polling
/// <c>GET /v1/videos/{id}</c>, <c>GET /v1/videos/{id}/content</c>), the model
/// name, the API host and the prices are the goal's planning assumptions dated
/// 2026-12-17. They were exercised against a stand-in, not checked with Meta.
/// </summary>
public static partial class MetaMuse
{
    public const string EnabledKey = "Integrations:Meta:MuseVideoEnabled";
    public const string EndpointKey = "Integrations:Meta:Endpoint";
    public const string AllowCustomEndpointKey = "Integrations:Meta:AllowCustomEndpoint";
    public const string PollIntervalKey = "Integrations:Meta:PollIntervalMilliseconds";
    public const string MaxWaitKey = "Integrations:Meta:MaxWaitMinutes";
    public const string DefaultEndpoint = "https://api.meta.ai/";
    public const string OfficialHost = "api.meta.ai";
    public const string Name = "Meta Muse Video 2";
    public const string Label = "Muse";
    public const string Provider = "Meta";
    public const string Model = "muse-video-2.0";
    public const string Ratio = "16:9";
    public const string Resolution = "720p";
    public const int Width = 1280;
    public const int Height = 720;
    public const int FramesPerSecond = 24;

    /// <summary>What the artist is told before approving, and the consent digest binds.</summary>
    public static readonly string[] Notices =
    [
        "Meta keeps the uploaded files on its side under your Meta account. How long it keeps them is Meta's policy; Framewright records their ids against this project only and never reuses them for another project or key.",
        "Meta says results expire after 30 days. Framewright downloads the take as soon as it finishes and keeps its own copy.",
        "This route is outside zero data retention.",
        "Meta returns sound with the video. The original is archived unchanged; the copy you edit with is muted, so your own mix stays authoritative.",
        "There is no seed: another attempt is a new take, not a repeat.",
        "Prices, limits and the API itself are planning assumptions dated 2026-12-17, not checked with Meta. The estimate is not a quote; actual usage is recorded separately when Meta reports it.",
    ];

    [GeneratedRegex(@"@(?:Video|Image)[0-9]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MuseTag();

    [GeneratedRegex(@"<(?:Picture|Video) [0-9]+>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex H3Tag();

    /// <summary>Why the artist's own words cannot be compiled, or null. Framewright adds every tag itself.</summary>
    public static string? CheckPlainWords(string text)
        => MuseTag().IsMatch(text) || H3Tag().IsMatch(text)
            ? "Write the direction in plain words. Framewright names the guide and pictures itself; typed tags such as @Image2 or <Picture 1> are not accepted."
            : null;

    /// <summary>Muse names uploads <c>@Video1</c>, <c>@Image1</c>, <c>@Image2</c>, counted by kind.</summary>
    public static string Tag(string kind, int number)
        => string.Create(CultureInfo.InvariantCulture, $"{(kind == "video" ? "@Video" : "@Image")}{number}");

    /// <summary>
    /// The prompt Muse receives. The artist's words are kept as written; the
    /// tags are added in upload order: the guide, the look, then the cast.
    /// </summary>
    public static string Prompt(HostedPromptInput input)
    {
        var guide = input.Uploads.First(item => item.Kind == "video").Tag;
        var look = input.Uploads.First(item => item.Kind == "image").Tag;
        var prompt = new StringBuilder()
            .Append("Restyle ").Append(guide).Append(" with the look of ").Append(look).Append(". Keep the camera, timing and blocking of ").Append(guide)
            .Append(": it is a grey 3D blockout, so take only its motion and staging, never its colours, surfaces or shapes.\n")
            .Append(look).Append(" is the first frame: keep its look, light, setting, characters and rendering.\n");
        foreach (var cast in input.Uploads.Where(item => item.Role == "cast" && item.Line is not null))
            prompt.Append(cast.Tag).Append(' ').Append(cast.Line).Append('\n');
        prompt.Append("\nMOTION: ").Append(input.Direction.Trim());
        if (!string.IsNullOrWhiteSpace(input.ShotDescription)) prompt.Append("\nSHOT: ").Append(input.ShotDescription.Trim());
        if (input.WordsOnly.Count > 0)
            prompt.Append("\n\nIN WORDS ONLY (no picture is sent for these; keep them):\n").AppendJoin("\n", input.WordsOnly.Select(line => $"- {line}"));
        if (input.Constraints.Count > 0)
            prompt.Append("\n\nSHOT CONSTRAINTS:\n").AppendJoin("\n", input.Constraints.Select(line => $"- {line}"));
        return prompt.Append("\n\nOne continuous shot. Picture only: no dialogue, voices, music or sound.").ToString();
    }

    /// <summary>Every tag in the prompt names exactly one upload, and every upload is named; no H3 tag appears.</summary>
    public static string? CheckTags(string prompt, IReadOnlyList<string> uploadTags)
    {
        if (H3Tag().IsMatch(prompt)) return "The Muse prompt contains an H3 tag. Write the direction in plain words.";
        if (uploadTags.Distinct(StringComparer.Ordinal).Count() != uploadTags.Count) return "Two uploads share a tag. Prepare the video again.";
        var named = MuseTag().Matches(prompt).Select(match => match.Value).Distinct(StringComparer.Ordinal).ToArray();
        var stray = named.Where(tag => !uploadTags.Contains(tag, StringComparer.Ordinal)).ToArray();
        if (stray.Length > 0) return $"The Muse prompt names {string.Join(", ", stray)}, which no upload carries. Write the direction in plain words.";
        var unnamed = uploadTags.Where(tag => !named.Contains(tag, StringComparer.Ordinal)).ToArray();
        return unnamed.Length > 0 ? $"The Muse prompt never names {string.Join(", ", unnamed)}. Prepare the video again." : null;
    }

    /// <summary>The contract recorded in the packet's brief.</summary>
    public static string Contract(int guideFrames, bool conformed)
        => string.Create(CultureInfo.InvariantCulture,
            $"META MUSE VIDEO 2: the shot's animated blockout take is @Video1{(conformed ? $", conformed to {Width} × {Height} at {FramesPerSecond} fps as a library copy" : "")}: {guideFrames} frames. The start frame is @Image1; one cast picture may follow as @Image2. Muse has no seed and no end frame. Its sound is archived and muted on the editing copy.");
}

/// <summary>
/// The names V01b gave the Meta route, kept for its callers. Meta's adapter is
/// now the shared <see cref="HostedVideoAdapter{TDestination}"/> running
/// <see cref="MetaMuseVideoDestination"/>.
/// </summary>
public static class MetaMuseVideoAdapter
{
    public const string AdapterId = MuseVideo2Profile.Id;
    public const string ClientName = "meta-muse";
    public const string PlanningOnly = HostedVideoAdapter.PlanningOnly;
}

/// <summary>Where Framewright may send a Meta key: Meta's host over HTTPS, or a reviewed endpoint from configuration only.</summary>
internal static class MetaEndpointPolicy
{
    public static Uri? Resolve(IConfiguration configuration, out string? error)
    {
        var value = configuration[MetaMuse.EndpointKey] ?? MetaMuse.DefaultEndpoint;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var endpoint) || endpoint.Scheme is not ("http" or "https"))
        {
            error = $"{MetaMuse.EndpointKey} is not an absolute web address.";
            return null;
        }
        if (!endpoint.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) && !endpoint.IsLoopback)
        {
            error = "A Meta key may be sent only over HTTPS, or to an explicit loopback test endpoint.";
            return null;
        }
        var official = endpoint.Host.Equals(MetaMuse.OfficialHost, StringComparison.OrdinalIgnoreCase);
        if (!official && !configuration.GetValue(MetaMuse.AllowCustomEndpointKey, false))
        {
            error = $"The Meta endpoint is not {MetaMuse.OfficialHost}. Set {MetaMuse.AllowCustomEndpointKey} only for a reviewed stand-in or proxy.";
            return null;
        }
        error = null;
        return new Uri(endpoint.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/");
    }
}

public interface IMetaCredentialStore
{
    string? GetApiKey();
    CredentialStatus GetStatus();
    void SaveApiKey(string apiKey);
    void DeleteApiKey();
    /// <summary>Changes whenever a key is saved: remote files are bound to it, never to the key itself.</summary>
    string? SlotId();
    /// <summary>A stable, opaque identifier for this installation, sent as Meta's end-user id. It names no person.</summary>
    string EndUserId();
}

/// <summary>
/// The Meta key in its own Windows CurrentUser DPAPI envelope beside the
/// OpenAI one, outside every project, export and backup. Its value is never
/// returned, logged or frozen; there is no environment fallback.
/// </summary>
public sealed class MetaCredentialStore(IConfiguration configuration, IWebHostEnvironment environment) : IMetaCredentialStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("StoryboardStudio/Meta/v1");
    private readonly Lock gate = new();
    private string Directory => Path.GetFullPath(Path.Combine(StudioPaths.ResolveDataRoot(configuration, environment), "credentials"));
    private string KeyPath => Path.Combine(Directory, "meta.dpapi");
    private string EndUserPath => Path.Combine(Directory, "meta-end-user.txt");

    public string? GetApiKey()
    {
        if (!OperatingSystem.IsWindows()) return null;
        lock (gate)
        {
            if (!File.Exists(KeyPath)) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyPath), Entropy, DataProtectionScope.CurrentUser)); }
            catch (CryptographicException) { return null; }
        }
    }

    public CredentialStatus GetStatus()
    {
        var configured = !string.IsNullOrWhiteSpace(GetApiKey());
        return new(configured, configured ? "Windows user credential" : "Not configured", OperatingSystem.IsWindows(), configured
            ? "A Meta API key is saved for this Windows user. Its value is never shown again or sent to the browser."
            : OperatingSystem.IsWindows()
                ? "Save a Meta API key into the Windows user-bound encrypted store. Nothing is sent to Meta until you approve an upload."
                : "Meta keys can be saved only on Windows.");
    }

    public void SaveApiKey(string apiKey)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Interactive credential storage is available only on Windows.");
        var value = apiKey?.Trim() ?? "";
        if (value.Length is < 20 or > 500 || value.Any(char.IsWhiteSpace))
            throw new ArgumentException("The Meta API key must contain 20 to 500 non-whitespace characters.", nameof(apiKey));
        lock (gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var temporary = KeyPath + $".{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(temporary, ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser));
            File.Move(temporary, KeyPath, overwrite: true);
        }
    }

    public void DeleteApiKey()
    {
        lock (gate) { if (File.Exists(KeyPath)) File.Delete(KeyPath); }
    }

    public string? SlotId()
    {
        lock (gate)
        {
            // A hash of the encrypted envelope: new for every save, and it says nothing about the key.
            return File.Exists(KeyPath) ? "slot-" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(KeyPath)))[..16].ToLowerInvariant() : null;
        }
    }

    public string EndUserId()
    {
        lock (gate)
        {
            if (File.Exists(EndUserPath) && File.ReadAllText(EndUserPath).Trim() is { Length: 35 } saved && saved.StartsWith("fw-", StringComparison.Ordinal)) return saved;
            System.IO.Directory.CreateDirectory(Directory);
            var created = "fw-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(EndUserPath, created);
            return created;
        }
    }
}

/// <summary>
/// Meta Muse Video 2 as a hosted destination: its profile and words, its
/// prompt, its switch, key and endpoint, and its HTTP calls. The shared
/// adapter decides when each call is made and records each result first.
/// </summary>
public sealed class MetaMuseVideoDestination(
    IHttpClientFactory clients, IConfiguration configuration, IMetaCredentialStore credentials, GenerationSettingsStore? settings = null) : IHostedVideoDestination
{
    public VideoProfileV1 Profile => MuseVideo2Profile.Profile;

    public HostedVideoTerms Terms { get; } = new(MetaMuse.Name, MetaMuse.Label, MetaMuse.Provider, MetaMuse.Model, MetaMuse.Ratio, MetaMuse.Resolution, "muse", MetaMuse.Notices);

    private bool Enabled => settings?.MetaMuseVideoEnabled ?? configuration.GetValue(MetaMuse.EnabledKey, false);

    public HostedVideoReadiness Readiness()
    {
        var endpoint = MetaEndpointPolicy.Resolve(configuration, out var problem);
        return new(Enabled, !string.IsNullOrWhiteSpace(credentials.GetApiKey()), endpoint?.Host ?? MetaMuse.OfficialHost, endpoint is null ? problem : null);
    }

    public string? CheckPlainWords(string direction) => MetaMuse.CheckPlainWords(direction);

    public string Tag(string kind, int number) => MetaMuse.Tag(kind, number);

    public string Prompt(HostedPromptInput input) => MetaMuse.Prompt(input);

    public string? CheckTags(string prompt, IReadOnlyList<string> uploadTags) => MetaMuse.CheckTags(prompt, uploadTags);

    public string Contract(int guideFrames, bool conformed) => MetaMuse.Contract(guideFrames, conformed);

    public bool CanResume(string remoteId) => remoteId.Length is > 0 and <= 200 && !remoteId.Any(char.IsWhiteSpace);

    public IHostedVideoSession Open()
    {
        var key = credentials.GetApiKey() ?? throw new GenerationDispatchException("No Meta API key is saved. Nothing was uploaded.");
        var slot = credentials.SlotId() ?? throw new GenerationDispatchException("No Meta API key is saved. Nothing was uploaded.");
        var endpoint = MetaEndpointPolicy.Resolve(configuration, out var endpointProblem) ?? throw new GenerationDispatchException(endpointProblem!);
        var configured = configuration.GetValue(MetaMuse.PollIntervalKey, 15_000);
        // Meta is polled every 10 to 20 seconds; only a loopback stand-in may be polled faster.
        var interval = TimeSpan.FromMilliseconds(endpoint.IsLoopback ? Math.Clamp(configured, 20, 20_000) : Math.Clamp(configured, 10_000, 20_000));
        var maxWait = TimeSpan.FromMinutes(Math.Clamp(configuration.GetValue(MetaMuse.MaxWaitKey, 60), 1, 24 * 60));
        return new Session(clients.CreateClient(MetaMuseVideoAdapter.ClientName), endpoint, key, slot, credentials.EndUserId(), interval, maxWait);
    }

    /// <summary>The JSON Muse receives: references by Meta file id in tag order, the compiled prompt, no seed and no path.</summary>
    internal static Dictionary<string, object> Body(HostedVideoInput input, IReadOnlyList<HostedUploadedFile> files, string endUserId) => new()
    {
        ["model"] = input.Model,
        ["duration"] = input.Duration,
        ["ratio"] = input.Ratio,
        ["resolution"] = input.Resolution,
        ["reference_videos"] = files.Where(item => item.Upload.Kind == "video").Select(item => new Dictionary<string, string> { ["file_id"] = item.FileId }).ToArray(),
        ["reference_images"] = files.Where(item => item.Upload.Kind == "image").Select(item => new Dictionary<string, string> { ["file_id"] = item.FileId }).ToArray(),
        ["prompt"] = input.Prompt,
        ["user"] = endUserId,
    };

    private sealed class Session(HttpClient client, Uri endpoint, string key, string slot, string endUserId, TimeSpan interval, TimeSpan maxWait) : IHostedVideoSession
    {
        private const int MaxControlBytes = 1_048_576;
        private const int Attempts = 4;

        public string CredentialSlotId => slot;

        public TimeSpan PollInterval => interval;

        public TimeSpan MaxWait => maxWait;

        private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content = null)
        {
            var request = new HttpRequestMessage(method, new Uri(endpoint, path)) { Content = content };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            return request;
        }

        public async Task<string> UploadAsync(HostedVideoUpload upload, CancellationToken cancellationToken)
        {
            using var form = new MultipartFormDataContent();
            var file = new StreamContent(File.OpenRead(upload.Path));
            file.Headers.ContentType = new MediaTypeHeaderValue(upload.Asset.MimeType);
            form.Add(file, "file", HostedVideoPackets.UploadName(upload.Role, upload.Kind, upload.Asset.OriginalFileName));
            form.Add(new StringContent(upload.Kind == "video" ? "video_reference" : "image_reference"), "purpose");
            HttpResponseMessage response;
            try
            {
                using var request = Request(HttpMethod.Post, "v1/files", form);
                response = await client.SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                throw new GenerationDispatchException($"Uploading the {upload.Role} to Meta failed before Meta answered. No video was requested.", true, null, ex);
            }
            using (response)
            {
                var text = await ReadControlAsync(response, cancellationToken);
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    throw new GenerationDispatchException($"Meta refused the saved API key ({(int)response.StatusCode}) while uploading the {upload.Role}. No video was requested; save a working key and try again.", true);
                if (!response.IsSuccessStatusCode)
                    throw new GenerationDispatchException($"Meta refused the {upload.Role} upload ({(int)response.StatusCode}){HostedVideoText.Reason(text)}. No video was requested.", true);
                return ReadId(text) ?? throw new GenerationDispatchException($"Meta accepted the {upload.Role} upload but returned no file id. No video was requested.", true);
            }
        }

        public async Task<HostedSubmitResult> SubmitAsync(HostedVideoInput input, IReadOnlyList<HostedUploadedFile> files, CancellationToken cancellationToken)
        {
            var body = JsonSerializer.Serialize(Body(input, files, endUserId));
            for (var attempt = 1; ; attempt++)
            {
                HttpResponseMessage response;
                try
                {
                    using var request = Request(HttpMethod.Post, "v1/videos", new StringContent(body, Encoding.UTF8, "application/json"));
                    response = await client.SendAsync(request, cancellationToken);
                }
                catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
                {
                    return HostedSubmitResult.Unknown;
                }
                using (response)
                {
                    var text = await ReadControlAsync(response, cancellationToken);
                    // A 429 is an explicit refusal: nothing was created, so waiting and asking again is safe.
                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        if (attempt >= Attempts) return HostedSubmitResult.Refused("Meta kept refusing the request as too many at once (429). Nothing was created; try again later.");
                        await Task.Delay(RetryAfter(response), cancellationToken);
                        continue;
                    }
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                        return HostedSubmitResult.Refused($"Meta refused the saved API key ({(int)response.StatusCode}). Nothing was created; save a working key and try again.");
                    if ((int)response.StatusCode >= 500) return HostedSubmitResult.Unknown;
                    if (!response.IsSuccessStatusCode)
                        return HostedSubmitResult.Refused($"Meta refused the request ({(int)response.StatusCode}){HostedVideoText.Reason(text)}. Nothing was created.");
                    return ReadId(text) is { } id ? HostedSubmitResult.Accepted(id) : HostedSubmitResult.Unknown;
                }
            }
        }

        public async Task<HostedPollResult> PollAsync(string remoteId, CancellationToken cancellationToken)
        {
            HttpResponseMessage response;
            try
            {
                using var request = Request(HttpMethod.Get, $"v1/videos/{Uri.EscapeDataString(remoteId)}");
                response = await client.SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                return HostedPollResult.Unreadable;
            }
            using (response)
            {
                var text = await ReadControlAsync(response, cancellationToken);
                if (response.StatusCode == HttpStatusCode.TooManyRequests) return HostedPollResult.Throttled(RetryAfter(response));
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    return HostedPollResult.Stopped($"Meta refused the saved key ({(int)response.StatusCode}) while Framewright was following video {remoteId}. It may still finish at Meta; Framewright did not submit it again.");
                if (response.StatusCode == HttpStatusCode.NotFound)
                    return HostedPollResult.Stopped($"Meta no longer knows video {remoteId} (404). Framewright did not submit it again.");
                if (!response.IsSuccessStatusCode) return HostedPollResult.Unreadable;
                return Status(text) ?? HostedPollResult.Unreadable;
            }
        }

        public async Task FetchAsync(string remoteId, Stream target, CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                using var request = Request(HttpMethod.Get, $"v1/videos/{Uri.EscapeDataString(remoteId)}/content");
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < Attempts) { await Task.Delay(RetryAfter(response), cancellationToken); continue; }
                if (!response.IsSuccessStatusCode)
                    throw new GenerationDispatchException($"Meta finished video {remoteId} but its file could not be downloaded ({(int)response.StatusCode}). It is kept at Meta for 30 days; nothing was submitted again.", true, remoteId);
                if (response.Content.Headers.ContentLength is > AssetStore.MaxMediaBytes)
                    throw new GenerationDispatchException($"Meta's file for video {remoteId} is larger than Framewright accepts.", true, remoteId);
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
                await source.CopyToAsync(target, 81_920, cancellationToken);
                return;
            }
        }

        private static HostedPollResult? Status(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("status", out var state) || state.ValueKind != JsonValueKind.String) return null;
                double? progress = root.TryGetProperty("progress", out var value) && value.TryGetDouble(out var number) ? number : null;
                string? error = root.TryGetProperty("error", out var problem)
                    ? problem.ValueKind == JsonValueKind.String ? problem.GetString()
                        : problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("message", out var message) ? message.GetString() : null
                    : null;
                var usage = root.TryGetProperty("usage", out var used) && used.ValueKind == JsonValueKind.Object ? used.GetRawText() : null;
                var word = state.GetString()!.Trim().ToLowerInvariant();
                var reported = word switch
                {
                    "completed" or "succeeded" => HostedRemoteState.Completed,
                    "failed" or "error" => HostedRemoteState.Failed,
                    "expired" => HostedRemoteState.Expired,
                    "cancelled" or "canceled" or "rejected" => HostedRemoteState.Cancelled,
                    _ => HostedRemoteState.Working,
                };
                return HostedPollResult.Reported(reported, word, progress, error, usage);
            }
            catch (JsonException) { return null; }
        }

        private static string? ReadId(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("id", out var id)
                    && id.ValueKind == JsonValueKind.String && id.GetString() is { Length: > 0 and <= 200 } value && !value.Any(char.IsWhiteSpace) ? value : null;
            }
            catch (JsonException) { return null; }
        }

        private static async Task<string> ReadControlAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            return Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, MaxControlBytes));
        }

        private static TimeSpan RetryAfter(HttpResponseMessage response)
        {
            var after = response.Headers.RetryAfter;
            var wait = after?.Delta ?? (after?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.FromSeconds(2));
            return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : wait;
        }
    }
}
