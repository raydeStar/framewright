using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StoryboardStudio.Api.Persistence;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using Bench = StoryboardStudio.Api.Tests.DirectedPerformanceP04MotionCandidateTests.Bench;
using MotionCompiler = StoryboardStudio.Api.Tests.DirectedPerformanceP04MotionCandidateTests.MotionCompiler;

namespace StoryboardStudio.Api.Tests;

/// <summary>
/// G02 · an approved motion candidate exported as a framewright.motion-package/1
/// folder. The approved attempts are made through P04's own bench and compiler
/// double; the data root is then reopened with a compiler double that also
/// answers the motion-package stage the way the real one's contract says, and
/// whose package can be made to lie one part at a time. The opt-in check
/// against the real compiler lives in DirectedPerformanceG02RealCompilerTests.
/// </summary>
public sealed class DirectedPerformanceG02MotionPackageTests
{
    private static readonly MotionPlanSpanRequest[] Plan = [new("approach", 0, 30), new("reach", 27, 75)];
    private static readonly string[] ExportSchema =
    [
        "IX_MotionPackageExports_AttemptId", "IX_MotionPackageExports_ProjectId_ClipId_Revision",
        "IX_MotionPackageExports_ProjectId_IdempotencyKey", "IX_MotionPackageExports_State", "MotionPackageExports",
    ];

    [Fact]
    public async Task AnApprovedCandidateBecomesAVerifiedPackageDownloadedAsTheSameZip()
    {
        using var bench = await PackageBench.CreateAsync();
        var view = await bench.ExportsAsync(bench.Approved);
        Assert.True(view.Exportable, view.Unavailable);
        Assert.Equal(("Arm_raise_A1", "framewright-figure", "CC0-1.0", "RightHandIKAlpha"), (view.DefaultClipName, view.SkeletonProfile, view.LicenseId, view.WeightCurve));
        // Each covered event at its exact time in the clip: (frame - 27) / 24 s, reduced.
        Assert.Equal([("grip", "contact_open", true, 5L, 8L), ("knock", "gameplay", false, 7L, 8L), ("release", "contact_close", true, 11L, 8L)],
            view.Events.Select(x => (x.Name, x.Kind, x.KindFixed, x.Numerator, x.Denominator)));
        Assert.Equal(["gameplay", "audio", "fx"], view.ChoosableKinds);
        Assert.Empty(view.Packages);

        var made = await bench.ExportAsync(bench.Approved, "Knock_A1", new() { ["knock"] = "audio" });
        Assert.False(made.Reused);
        var done = await bench.WaitAsync(made.Id);
        Assert.True(done.State == "Completed", done.Failure ?? done.Refusal);
        Assert.Equal(("knock-a1", "Knock_A1", 1, false), (done.ClipId, done.ClipName, done.Revision, done.Adopted));
        Assert.Equal($"fw-{bench.Approved:N}"[..15] + "-r1", done.PackageId);
        Assert.Equal([("grip", "contact_open"), ("knock", "audio"), ("release", "contact_close")], done.Events.Select(x => (x.Name, x.Kind)));
        Assert.Equal(
            ["motion-package.json", "clips/knock-a1.fbx", "clips/knock-a1.glb", "curves/knock-a1-RightHandIKAlpha.json", "license/LICENSE.txt",
             "receipts/build.json", "receipts/provenance.json", "rig/rest-pose.json", "rig/rig.fbx", "rig/skeleton.json"],
            done.Files.Select(x => x.Path));
        Assert.Equal(done.ManifestSha256, done.Files[0].Sha256);
        Assert.Equal(done.Files.Sum(x => x.Bytes), done.Bytes);

        // What the compiler was asked: the candidate's receipt by hash, exact fractions, the licence evidence, path-free provenance.
        var request = Assert.Single(bench.Compiler.Packages);
        Assert.Equal(MotionPackageExportService.RequestSchema, (string)request["schema"]!);
        Assert.Equal($"framewright-{done.Id:N}-motion-package", (string)request["request_id"]!);
        var attempt = await bench.AttemptAsync(bench.Approved);
        Assert.Equal(attempt.ReceiptSha256, (string)request["interaction"]!["receipt"]!["sha256"]!);
        Assert.Equal([("grip", "contact_open", 5, 8), ("knock", "audio", 7, 8), ("release", "contact_close", 11, 8)],
            request["clip"]!["events"]!.AsArray().Select(x => ((string)x!["name"]!, (string)x["kind"]!, (int)x["time"]!["numerator"]!, (int)x["time"]!["denominator"]!)));
        Assert.Equal(("CC0-1.0", Sha(await File.ReadAllBytesAsync(bench.LicensePath))),
            ((string)request["license"]!["id"]!, (string)request["license"]!["evidence"]!["sha256"]!));
        var provenance = request["provenance"]!.ToJsonString();
        Assert.Contains(attempt.ClipContentHash!, provenance);
        foreach (var secret in new[] { "HALL-010", "Hall actor", "The hand holds the handle", ":\\\\", "/Users/", "\\\\Users\\\\" })
            Assert.DoesNotContain(secret, provenance, StringComparison.OrdinalIgnoreCase);

        // The browser is told package-relative paths, hashes and words: never this machine's folders.
        foreach (var json in new[] { JsonSerializer.Serialize(await bench.ExportsAsync(bench.Approved)), JsonSerializer.Serialize(done) })
        {
            Assert.DoesNotContain(bench.DataRoot.Replace("\\", "\\\\"), json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(":\\\\", json);
            Assert.DoesNotContain("motion-packages", json);
        }

        // The download is the recorded folder, file for file, and the same bytes every time.
        var first = await bench.DownloadAsync(done.Id);
        var second = await bench.DownloadAsync(done.Id);
        Assert.Equal(Sha(first), Sha(second));
        using (var zip = new ZipArchive(new MemoryStream(first)))
        {
            Assert.Equal(done.Files.Select(x => $"{done.PackageId}/{x.Path}").Order(StringComparer.Ordinal), zip.Entries.Select(x => x.FullName));
            foreach (var entry in zip.Entries)
            {
                using var stream = entry.Open();
                using var copy = new MemoryStream();
                await stream.CopyToAsync(copy);
                var file = done.Files.Single(x => $"{done.PackageId}/{x.Path}" == entry.FullName);
                Assert.Equal((file.Sha256, file.Bytes), (Sha(copy.ToArray()), copy.Length));
            }
            // A motion package is not a shipment: no framewright.bundle.v1 manifest travels with it.
            Assert.DoesNotContain(zip.Entries, x => x.Name == ShippingService.ManifestFileName);
        }
        Assert.Equal(1, bench.Compiler.PackageRuns);
    }

    [Fact]
    public async Task TheSameInputsReturnTheSamePackageAndAChangedInputMakesTheNextRevision()
    {
        using var bench = await PackageBench.CreateAsync();
        var key = Guid.NewGuid().ToString("N");
        var first = await bench.WaitAsync((await bench.ExportAsync(bench.Approved, null, [], key)).Id);
        Assert.Equal(("Completed", 1, "Arm_raise_A1"), (first.State, first.Revision, first.ClipName));

        // The same choices under another key, or the same key again: the same export, the same hashes, no second run.
        var again = await bench.ExportAsync(bench.Approved, "Arm_raise_A1", new() { ["knock"] = "gameplay" });
        Assert.Equal((first.Id, first.ManifestSha256, true), (again.Id, again.ManifestSha256, again.Reused));
        var replay = await bench.ExportAsync(bench.Approved, null, [], key);
        Assert.Equal((first.Id, true), (replay.Id, replay.Reused));
        using (var other = await bench.TryExportAsync(bench.Approved, "Other_A1", [], key))
            Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
        Assert.Equal(1, bench.Compiler.PackageRuns);

        // A changed kind is a changed input: the next revision of the same clip, a new package, the old one kept.
        var second = await bench.WaitAsync((await bench.ExportAsync(bench.Approved, null, new() { ["knock"] = "fx" })).Id);
        Assert.Equal(("Completed", 2, "arm-raise-a1"), (second.State, second.Revision, second.ClipId));
        Assert.NotEqual(first.Id, second.Id);
        Assert.NotEqual(first.InputsHash, second.InputsHash);
        Assert.NotEqual(first.ManifestSha256, second.ManifestSha256);
        Assert.EndsWith("-r2", second.PackageId);
        Assert.Equal([2, 1], (await bench.ExportsAsync(bench.Approved)).Packages.Select(x => x.Revision));
        Assert.Equal(first.ManifestSha256, (await bench.GetAsync(first.Id)).ManifestSha256);
        // The view starts from the last export's choices.
        Assert.Equal("fx", (await bench.ExportsAsync(bench.Approved)).Events.Single(x => x.Name == "knock").Kind);

        // Asking for the first choices again returns the first package, not a third.
        var back = await bench.ExportAsync(bench.Approved, null, new() { ["knock"] = "gameplay" });
        Assert.Equal((first.Id, true), (back.Id, back.Reused));
        // A new clip name is a new clip id, and its own first revision.
        var renamed = await bench.WaitAsync((await bench.ExportAsync(bench.Approved, "Door_Knock", [])).Id);
        Assert.Equal(("door-knock", 1), (renamed.ClipId, renamed.Revision));
        Assert.Equal(3, bench.Compiler.PackageRuns);

        // A change to the approved candidate's inputs is also a new revision: the licence evidence is re-hashed every time.
        using var changed = await bench.ReopenAsync(licenseText: "Framewright test fixture motions, relicensed text.\n");
        var relicensed = await changed.WaitAsync((await changed.ExportAsync(changed.Approved, null, new() { ["knock"] = "gameplay" })).Id);
        Assert.Equal((3, false), (relicensed.Revision, relicensed.Reused));
        Assert.NotEqual(first.InputsHash, relicensed.InputsHash);
    }

    [Fact]
    public async Task OnlyAnApprovedAttemptWhoseClipIsStillTheOneApprovedIsExported()
    {
        using var bench = await PackageBench.CreateAsync(extraAttempts: true);
        foreach (var (undecided, words) in new[] { (bench.Pending!.Value, "is not approved"), (bench.Rejected!.Value, "is not approved") })
        {
            var view = await bench.ExportsAsync(undecided);
            Assert.False(view.Exportable);
            Assert.Contains(words, view.Unavailable);
            Assert.Empty(view.Events);
            using var refused = await bench.TryExportAsync(undecided, null, []);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Contains(words, await refused.Content.ReadAsStringAsync());
        }
        using (var missing = await bench.TryExportAsync(Guid.NewGuid(), null, []))
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        // The approved clip must still be the clip approved: its candidate file, its receipt, its library bytes and the licence evidence.
        var attempt = await bench.AttemptAsync(bench.Approved);
        var directory = Path.Combine(bench.DataRoot, "motion-candidates", bench.Approved.ToString("N"), "candidate");
        foreach (var (path, words) in new[]
                 {
                     (Path.Combine(directory, "candidate.glb"), "candidate file has changed"),
                     (Path.Combine(directory, "receipt.json"), "receipt for attempt 1 has changed"),
                     (bench.StoredClipPath(attempt.ClipAssetId!.Value), "bytes in the library are not the ones approved"),
                     (bench.LicensePath, "licence evidence has changed"),
                 })
        {
            var original = await File.ReadAllBytesAsync(path);
            await File.WriteAllBytesAsync(path, [.. original, 0x20]);
            try
            {
                var view = await bench.ExportsAsync(bench.Approved);
                Assert.False(view.Exportable);
                Assert.Contains(words, view.Unavailable);
                using var refused = await bench.TryExportAsync(bench.Approved, null, []);
                Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
                Assert.Contains(words, await refused.Content.ReadAsStringAsync());
            }
            finally { await File.WriteAllBytesAsync(path, original); }
        }
        Assert.Equal(0, await bench.ExportRowsAsync());

        // Choices the package cannot hold are refused by name, and nothing is queued.
        foreach (var (name, kinds, words) in new (string?, Dictionary<string, string>, string)[]
                 {
                     ("9Lives", [], "starts with a letter"),
                     ("Has space", [], "starts with a letter"),
                     (null, new() { ["knock"] = "voice" }, "gameplay, audio or fx"),
                     (null, new() { ["grip"] = "gameplay" }, "grip is where the contact opens, so its kind is contact_open"),
                     (null, new() { ["release"] = "contact_open" }, "its kind is contact_close"),
                     (null, new() { ["knock"] = "contact_open" }, "gameplay, audio or fx"),
                     (null, new() { ["plant"] = "fx" }, "has no event plant"),
                 })
        {
            using var refused = await bench.TryExportAsync(bench.Approved, name, kinds);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains(words, await refused.Content.ReadAsStringAsync());
        }
        using (var keyless = await bench.Client.PostAsJsonAsync($"/api/motion-candidates/{bench.Approved}/motion-packages", new CreateMotionPackageRequest(null, null, "short")))
            Assert.Equal(HttpStatusCode.BadRequest, keyless.StatusCode);

        // A compiler that cannot package is unavailable, and nothing is queued or run.
        foreach (var (capabilities, words) in new[]
                 {
                     (PackagingCompiler.Ready() with { Stages = [MotionCompiler.Stage("interaction-candidate", MotionCompiler.InteractionSchema)] }, "has no motion-package stage"),
                     (PackagingCompiler.Ready() with { Stages = [PackagingCompiler.PackageStage("reference-asset-compiler.motion-package-request.v2")] }, "does not read reference-asset-compiler.motion-package-request.v1"),
                     (PackagingCompiler.Ready() with { Commissioned = false }, "not commissioned"),
                     (PackagingCompiler.Ready() with { Stages = [PackagingCompiler.PackageStage(MotionPackageExportService.RequestSchema) with { Available = false, Missing = ["blender"] }] }, "unavailable here: blender"),
                 })
        {
            bench.Compiler.Capabilities = capabilities;
            var view = await bench.ExportsAsync(bench.Approved);
            Assert.False(view.Exportable);
            Assert.Contains(words, view.Unavailable);
            using var refused = await bench.TryExportAsync(bench.Approved, null, []);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        }
        Assert.Equal(0, await bench.ExportRowsAsync());
        Assert.Equal(0, bench.Compiler.PackageRuns);
        Assert.False(Directory.Exists(Path.Combine(bench.DataRoot, "motion-packages")));
    }

    [Fact]
    public async Task APackageTheStudioCannotVerifyIsNeverRecorded()
    {
        using var bench = await PackageBench.CreateAsync();
        var cases = new (string Words, Action<PackagingCompiler> Break)[]
        {
            ("is in the folder but not in the manifest", c => c.AfterPackage = dir => File.WriteAllText(Path.Combine(dir, "notes.txt"), "stray")),
            ("receipts/build.json names this workstation", c => c.BeforeManifest = (dir, _) => File.AppendAllText(Path.Combine(dir, "receipts", "build.json"), bench.DataRoot)),
            ("rig/rig.fbx names this workstation", c => c.BeforeManifest = (dir, _) => File.AppendAllText(Path.Combine(dir, "rig", "rig.fbx"), "D:\\Users\\someone\\scene.blend")),
            ("names this workstation", c => c.BeforeManifest = (dir, _) => File.AppendAllBytes(Path.Combine(dir, "clips", "arm-raise-a1.fbx"), Encoding.Unicode.GetBytes(bench.DataRoot.ToUpperInvariant()))),
            ("rig/skeleton.json does not match its sha256", c => c.AfterPackage = dir => File.WriteAllText(Path.Combine(dir, "rig", "skeleton.json"),
                File.ReadAllText(Path.Combine(dir, "rig", "skeleton.json")).Replace("\"cm\"", "\"mm\"", StringComparison.Ordinal))),
            ("rig/rig.fbx is not the size the manifest records", c => c.AfterPackage = dir => File.AppendAllText(Path.Combine(dir, "rig", "rig.fbx"), " ")),
            ("is not a package-relative path inside the package", c => c.BeforeManifest = (_, m) => m["rig"]!["files"]!["fbx"]!["path"] = "../escape.fbx"),
            ("manifest names a local path", c => c.BeforeManifest = (_, m) => m["producer"]!["version"] = "C:/builds/rac"),
            ("are not the events, kinds and times asked for", c => c.BeforeManifest = (_, m) => m["clips"]![0]!["events"]![1]!["kind"] = "fx"),
            ("are not the events, kinds and times asked for", c => c.BeforeManifest = (_, m) => m["clips"]![0]!["events"]![1]!["time"]!["numerator"] = 8),
            ("not the clip and revision asked for", c => c.BeforeManifest = (_, m) => m["clips"]![0]!["revision"] = 7),
            ("manifest is not the one the receipt names", c => c.TamperReceipt = r => r["package"]!["manifest_sha256"] = new string('0', 64)),
            ("answers request framewright-elsewhere", c => c.TamperReceipt = r => r["request_id"] = "framewright-elsewhere"),
            ("claims a human approval", c => c.TamperReceipt = r => r["human_approved"] = true),
        };
        foreach (var (words, breakIt) in cases)
        {
            bench.Compiler.Reset();
            breakIt(bench.Compiler);
            var export = await bench.WaitAsync((await bench.ExportAsync(bench.Approved, null, [])).Id);
            Assert.True(export.State == "Failed", $"{words}: {export.State}");
            Assert.Contains(words, export.Failure);
            Assert.Contains("It was not recorded.", export.Failure);
            Assert.DoesNotContain(bench.DataRoot, export.Failure, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(export.Files);
            Assert.Null(export.ManifestSha256);
            using var download = await bench.Client.GetAsync($"/api/motion-packages/{export.Id}/download");
            Assert.Equal(HttpStatusCode.Conflict, download.StatusCode);
        }

        // The compiler's refusal is kept in its own words, with this machine's folders taken out.
        bench.Compiler.Reset();
        bench.Compiler.Refusal = $"the candidate export or its packet is missing from {bench.DataRoot}\\motion-candidates";
        var refused = await bench.WaitAsync((await bench.ExportAsync(bench.Approved, "Refused_A1", [])).Id);
        Assert.Equal("Refused", refused.State);
        Assert.Equal("the candidate export or its packet is missing from <local>\\motion-candidates", refused.Refusal);

        // A recorded package whose folder changed afterwards is never handed over.
        bench.Compiler.Reset();
        var good = await bench.WaitAsync((await bench.ExportAsync(bench.Approved, "Good_A1", [])).Id);
        Assert.Equal("Completed", good.State);
        var clip = Path.Combine(bench.DataRoot, "motion-packages", good.Id.ToString("N"), "package", "clips", "good-a1.fbx");
        await File.AppendAllTextAsync(clip, "x");
        using (var download = await bench.Client.GetAsync($"/api/motion-packages/{good.Id}/download"))
        {
            Assert.Equal(HttpStatusCode.Conflict, download.StatusCode);
            Assert.Contains("clips/good-a1.fbx no longer matches", await download.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task AnExportSurvivesARestartAndBelongsToItsProject()
    {
        var bench = await PackageBench.CreateAsync();
        try
        {
            var done = await bench.WaitAsync((await bench.ExportAsync(bench.Approved, null, new() { ["knock"] = "audio" })).Id);
            var zip = await bench.DownloadAsync(done.Id);
            bench = await bench.ReopenAsync();
            var after = await bench.GetAsync(done.Id);
            Assert.Equal(JsonSerializer.Serialize(done), JsonSerializer.Serialize(after));
            Assert.Equal(Sha(zip), Sha(await bench.DownloadAsync(done.Id)));
            Assert.Equal(0, bench.Compiler.PackageRuns);

            var home = (await bench.ExportRowAsync(done.Id)).ProjectId;
            var elsewhere = await bench.NewProjectAsync("Elsewhere");
            foreach (var url in new[] { $"/api/motion-packages/{done.Id}", $"/api/motion-packages/{done.Id}/download", $"/api/motion-candidates/{bench.Approved}/motion-packages" })
            {
                using var read = await bench.Client.GetAsync(url);
                Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
            }
            using (var create = await bench.TryExportAsync(bench.Approved, null, []))
                Assert.Equal(HttpStatusCode.NotFound, create.StatusCode);
            (await bench.Client.PostAsync($"/api/projects/{home}/activate", null)).EnsureSuccessStatusCode();
            Assert.Equal("Completed", (await bench.GetAsync(done.Id)).State);

            // Deleting the project removes its exports with it.
            (await bench.Client.PostAsync($"/api/projects/{elsewhere}/activate", null)).EnsureSuccessStatusCode();
            using (var delete = await bench.Client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/projects/{home}?acceptRatifiedLoss=true")))
                Assert.True(delete.IsSuccessStatusCode, await delete.Content.ReadAsStringAsync());
            Assert.Equal(0, await bench.ExportRowsAsync());
        }
        finally { bench.Dispose(); }
    }

    [Fact]
    public async Task ARestartReconcilesAnExportByItsOwnReceiptAndNeverResubmits()
    {
        // Stopped after the package and its receipt were written: adopted, checked, never run again.
        var hold = new TaskCompletionSource();
        var bench = await PackageBench.CreateAsync(new PackagingCompiler { HoldAfterOutputs = hold });
        try
        {
            var made = await bench.ExportAsync(bench.Approved, null, []);
            await bench.WaitForRunningAsync(made.Id, written: true);
            bench = await bench.ReopenAsync();
            var adopted = await bench.WaitAsync(made.Id);
            Assert.Equal(("Completed", true), (adopted.State, adopted.Adopted));
            Assert.Equal("Packaged; adopted after a restart.", adopted.Progress);
            Assert.Equal(0, bench.Compiler.PackageRuns);
            Assert.Equal(200, (int)(await bench.Client.GetAsync($"/api/motion-packages/{made.Id}/download")).StatusCode);

            // Stopped before anything was written: interrupted, nothing resubmitted.
            bench.Compiler.HoldBeforeOutputs = new TaskCompletionSource();
            var stopped = await bench.ExportAsync(bench.Approved, "Stopped_A1", []);
            await bench.WaitForRunningAsync(stopped.Id, written: false);
            bench = await bench.ReopenAsync();
            var interrupted = await bench.WaitAsync(stopped.Id);
            Assert.Equal("Interrupted", interrupted.State);
            Assert.Contains("no finished package was found. Nothing was resubmitted", interrupted.Failure);

            // Queued when Framewright stopped: interrupted before the compiler was started.
            bench.Compiler.HoldBeforeOutputs = new TaskCompletionSource();
            var queued = await bench.ExportAsync(bench.Approved, "Queued_A1", []);
            await bench.WaitForRunningAsync(queued.Id, written: false);
            bench = await bench.ReopenAsync(beforeOpen: root => Sql(root, $"""UPDATE "MotionPackageExports" SET "State" = 'Queued' WHERE upper("Id") = '{queued.Id.ToString().ToUpperInvariant()}'"""));
            var never = await bench.WaitAsync(queued.Id);
            Assert.Equal("Interrupted", never.State);
            Assert.Contains("before the compiler was started", never.Failure);

            // A receipt that answers another request is never adopted.
            bench.Compiler.HoldAfterOutputs = new TaskCompletionSource();
            bench.Compiler.TamperReceipt = r => r["request_id"] = "framewright-another-motion-package";
            var foreign = await bench.ExportAsync(bench.Approved, "Foreign_A1", []);
            await bench.WaitForRunningAsync(foreign.Id, written: true);
            bench = await bench.ReopenAsync();
            var refusedAdoption = await bench.WaitAsync(foreign.Id);
            Assert.Equal("Interrupted", refusedAdoption.State);
            Assert.Contains("answers another request", refusedAdoption.Failure);
            Assert.Equal(0, bench.Compiler.PackageRuns);
        }
        finally { bench.Dispose(); }
    }

    [Fact]
    public async Task ADatabaseFromBeforeMotionPackagesUpgradesWithABackup()
    {
        var bench = await PackageBench.CreateAsync();
        try
        {
            var attempt = await bench.AttemptAsync(bench.Approved);
            bench = await bench.ReopenAsync(beforeOpen: root => Sql(root, """
                DELETE FROM "SchemaMigrations" WHERE "Id" = '20261218-motion-package-exports-v38';
                DROP TABLE "MotionPackageExports";
                """));
            var backups = Directory.GetFiles(Path.Combine(bench.DataRoot, "schema-backups"), "framewright-before-20261218-motion-package-exports-v38-*.db");
            Assert.Single(backups);
            Assert.True(File.Exists(backups[0] + ".sha256"));
            await using (var copy = new SqliteConnection($"Data Source={backups[0]};Mode=ReadOnly;Pooling=False"))
            {
                await copy.OpenAsync();
                await using var tables = copy.CreateCommand();
                tables.CommandText = """SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'MotionPackageExports'""";
                Assert.Equal(0L, (long)(await tables.ExecuteScalarAsync() ?? -1L));
                await using var rows = copy.CreateCommand();
                rows.CommandText = """SELECT COUNT(*) FROM "MotionCandidates" WHERE "Decision" = 'Approved'""";
                Assert.Equal(1L, (long)(await rows.ExecuteScalarAsync() ?? 0L));
            }
            await using (var migrated = new SqliteConnection($"Data Source={Path.Combine(bench.DataRoot, "test.db")};Pooling=False"))
            {
                await migrated.OpenAsync();
                await using var ledger = migrated.CreateCommand();
                ledger.CommandText = """SELECT COUNT(*) FROM "SchemaMigrations" WHERE "Id" = '20261218-motion-package-exports-v38'""";
                Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
                await using var schema = migrated.CreateCommand();
                schema.CommandText = """SELECT name FROM sqlite_master WHERE tbl_name = 'MotionPackageExports' AND name NOT LIKE 'sqlite%'""";
                var names = new List<string>();
                await using (var reader = await schema.ExecuteReaderAsync())
                    while (await reader.ReadAsync()) names.Add(reader.GetString(0));
                Assert.Equal(ExportSchema, names.Order(StringComparer.Ordinal));
            }
            // The approved attempt is as it was, and can be exported.
            var after = await bench.AttemptAsync(bench.Approved);
            Assert.Equal((attempt.Decision, attempt.ClipContentHash, attempt.ReceiptSha256), (after.Decision, after.ClipContentHash, after.ReceiptSha256));
            Assert.Equal("Completed", (await bench.WaitAsync((await bench.ExportAsync(bench.Approved, null, [])).Id)).State);
        }
        finally { bench.Dispose(); }
    }

    private static void Sql(string root, string text)
    {
        using var connection = new SqliteConnection($"Data Source={Path.Combine(root, "test.db")};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = text;
        command.ExecuteNonQuery();
    }

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>
    /// Approved (and optionally pending and rejected) attempts made through P04's
    /// bench, then the same data root opened with the packaging compiler double.
    /// </summary>
    internal sealed class PackageBench : IDisposable
    {
        private readonly StudioApiFactory factory;
        private readonly bool owner;
        public HttpClient Client { get; }
        public PackagingCompiler Compiler { get; }
        public string DataRoot { get; }
        public string LibraryDirectory => DataRoot + "-library";
        public string LicensePath => Path.Combine(LibraryDirectory, "LICENSE.txt");
        public Guid Approved { get; private init; }
        public Guid? Pending { get; private init; }
        public Guid? Rejected { get; private init; }
        private bool disposeData = true;
        private bool disposed;

        private PackageBench(string dataRoot, PackagingCompiler compiler, bool owner)
        {
            DataRoot = dataRoot;
            Compiler = compiler;
            this.owner = owner;
            factory = new StudioApiFactory(dataRoot, deleteDataRoot: false, configureServices: services =>
            {
                services.RemoveAll<ICompilerGateway>();
                services.AddSingleton<ICompilerGateway>(compiler);
            }, settings: Settings(LibraryDirectory));
            Client = factory.CreateClient();
        }

        public IServiceProvider Services => factory.Services;

        public static async Task<PackageBench> CreateAsync(PackagingCompiler? compiler = null, bool extraAttempts = false)
        {
            var root = Bench.NewDataRoot();
            Guid approved;
            Guid? pending = null, rejected = null;
            using (var p04 = await Bench.CreateAsync(dataRoot: root))
            {
                var made = await p04.WaitAsync((await p04.CreateAsync(Plan)).Id);
                Assert.True(made.State == "Completed", made.Failure ?? made.Refusal);
                approved = (await p04.DecideAsync(made.Id, "Approved", "The hand holds the handle.")).Id;
                if (extraAttempts)
                {
                    pending = (await p04.WaitAsync((await p04.CreateAsync(Plan)).Id)).Id;
                    var turned = await p04.WaitAsync((await p04.CreateAsync(Plan)).Id);
                    rejected = (await p04.DecideAsync(turned.Id, "Rejected", "Too stiff.")).Id;
                }
            }
            return new PackageBench(root, compiler ?? new PackagingCompiler(), true) { Approved = approved, Pending = pending, Rejected = rejected };
        }

        /// <summary>Stops this application and opens the same data root again, as a restart does.</summary>
        public Task<PackageBench> ReopenAsync(PackagingCompiler? compiler = null, Action<string>? beforeOpen = null, string? licenseText = null)
        {
            disposeData = false;
            Dispose();
            beforeOpen?.Invoke(DataRoot);
            if (licenseText is not null) File.WriteAllText(LicensePath, licenseText);
            var next = compiler ?? new PackagingCompiler { Capabilities = Compiler.Capabilities };
            return Task.FromResult(new PackageBench(DataRoot, next, owner) { Approved = Approved, Pending = Pending, Rejected = Rejected });
        }

        private static Dictionary<string, string?> Settings(string library)
        {
            const string p = "Integrations:ReferenceAssetCompiler:MotionLibraries:0:";
            static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
            return new()
            {
                [p + "Id"] = "fixture",
                [p + "Name"] = "Fixture motions",
                [p + "Asset"] = "Framewright test figure",
                [p + "Path"] = Path.Combine(library, "fixture-motions.glb"),
                [p + "Sha256"] = Sha(Path.Combine(library, "fixture-motions.glb")),
                [p + "LicenseId"] = "CC0-1.0",
                [p + "LicenseEvidencePath"] = Path.Combine(library, "LICENSE.txt"),
                [p + "LicenseEvidenceSha256"] = Sha(Path.Combine(library, "LICENSE.txt")),
                [p + "SampleRate"] = "30",
                [p + "Rig"] = "framewright-figure",
            };
        }

        public async Task<MotionPackageExportsSummary> ExportsAsync(Guid attempt)
        {
            using var response = await Client.GetAsync($"/api/motion-candidates/{attempt}/motion-packages");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<MotionPackageExportsSummary>())!;
        }

        public Task<HttpResponseMessage> TryExportAsync(Guid attempt, string? clipName, Dictionary<string, string> kinds, string? key = null) =>
            Client.PostAsJsonAsync($"/api/motion-candidates/{attempt}/motion-packages", new CreateMotionPackageRequest(clipName, kinds, key ?? Guid.NewGuid().ToString("N")));

        public async Task<MotionPackageSummary> ExportAsync(Guid attempt, string? clipName, Dictionary<string, string> kinds, string? key = null)
        {
            using var response = await TryExportAsync(attempt, clipName, kinds, key);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<MotionPackageSummary>())!;
        }

        public async Task<MotionPackageSummary> GetAsync(Guid export)
        {
            using var response = await Client.GetAsync($"/api/motion-packages/{export}");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<MotionPackageSummary>())!;
        }

        public async Task<MotionPackageSummary> WaitAsync(Guid export)
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (true)
            {
                var summary = await GetAsync(export);
                if (summary.State is not ("Queued" or "Running")) return summary;
                if (DateTime.UtcNow > deadline) Assert.Fail($"Export {summary.Revision} is still {summary.State}: {summary.Progress}");
                await Task.Delay(40);
            }
        }

        /// <summary>Waits until the compiler holds this export: entered, or with its outputs written when <paramref name="written"/>.</summary>
        public async Task WaitForRunningAsync(Guid export, bool written)
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while ((await GetAsync(export)).State != "Running" || (written ? Compiler.Written : Compiler.Entered) < 1)
            {
                if (DateTime.UtcNow > deadline) Assert.Fail("The export never reached the compiler.");
                await Task.Delay(40);
            }
        }

        public async Task<byte[]> DownloadAsync(Guid export)
        {
            using var response = await Client.GetAsync($"/api/motion-packages/{export}/download");
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
            return await response.Content.ReadAsByteArrayAsync();
        }

        public async Task<MotionCandidateSummary> AttemptAsync(Guid attempt) =>
            (await Client.GetFromJsonAsync<MotionCandidateSummary>($"/api/motion-candidates/{attempt}"))!;

        public string StoredClipPath(Guid asset)
        {
            using var scope = Services.CreateScope();
            var record = scope.ServiceProvider.GetRequiredService<StudioDbContext>().Assets.IgnoreQueryFilters().AsNoTracking().Single(x => x.Id == asset);
            return scope.ServiceProvider.GetRequiredService<AssetStore>().StoredFilePath(record.StoragePath)!;
        }

        public async Task<int> ExportRowsAsync()
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().MotionPackageExports.IgnoreQueryFilters().CountAsync();
        }

        public async Task<MotionPackageExportRecord> ExportRowAsync(Guid export)
        {
            using var scope = Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<StudioDbContext>().MotionPackageExports.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == export);
        }

        public async Task<Guid> NewProjectAsync(string name)
        {
            using var created = await Client.PostAsJsonAsync("/api/projects", new
            {
                name, production = "Test", sequenceCode = "ELS-01", sequenceName = name,
                framesPerSecond = 24, aspectRatio = "16:9", deliveryWidth = 1920, deliveryHeight = 1080,
            });
            created.EnsureSuccessStatusCode();
            using var project = (await created.Content.ReadFromJsonAsync<JsonDocument>())!;
            var id = project.RootElement.GetProperty("id").GetGuid();
            (await Client.PostAsync($"/api/projects/{id}/activate", null)).EnsureSuccessStatusCode();
            return id;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            // The host stops first, so a held compiler run ends as a crash would leave it: still running, by its own identity.
            Client.Dispose();
            factory.Dispose();
            Compiler.Release();
            if (owner && disposeData) Bench.Delete(DataRoot);
        }
    }

    /// <summary>
    /// The compiler's motion-package stage as its contract describes it: it reads
    /// the request, checks the candidate receipt it names by hash, writes a
    /// package folder and a receipt. Each part can be made to lie, hang or refuse.
    /// </summary>
    internal sealed class PackagingCompiler : ICompilerGateway
    {
        public CompilerCapabilities Capabilities { get; set; } = Ready();
        public List<JsonObject> Packages { get; } = [];
        public int PackageRuns => Packages.Count;
        public int Entered;
        public int Written;
        public string? Refusal { get; set; }
        public Action<string, JsonObject>? BeforeManifest { get; set; }
        public Action<string>? AfterPackage { get; set; }
        public Action<JsonObject>? TamperReceipt { get; set; }
        public TaskCompletionSource? HoldBeforeOutputs { get; set; }
        public TaskCompletionSource? HoldAfterOutputs { get; set; }

        public static CompilerStage PackageStage(string accepts) =>
            new(MotionPackageExportService.Stage, "python", "Package one interaction candidate for a game engine.",
                MotionPackageExportService.ReceiptSchema, true, [], OutputSuffix: "", Options: [], Accepts: [accepts]);

        public static CompilerCapabilities Ready() => MotionCompiler.Ready() with
        {
            Stages = [.. MotionCompiler.Ready().Stages, PackageStage(MotionPackageExportService.RequestSchema)],
        };

        public void Reset()
        {
            Refusal = null; BeforeManifest = null; AfterPackage = null; TamperReceipt = null;
        }

        public void Release()
        {
            HoldBeforeOutputs?.TrySetCanceled();
            HoldAfterOutputs?.TrySetCanceled();
        }

        public Task<CompilerCapabilities> DescribeAsync(CancellationToken cancellationToken) => Task.FromResult(Capabilities);

        private static void Refresh(JsonNode? node, string work)
        {
            if (node is JsonArray array) foreach (var item in array) Refresh(item, work);
            if (node is not JsonObject o) return;
            if (o["path"] is JsonValue path && o.ContainsKey("sha256") && o.ContainsKey("bytes") && File.Exists(Path.Combine(work, (string)path!)))
            {
                var bytes = File.ReadAllBytes(Path.Combine(work, (string)path!));
                o["sha256"] = Sha(bytes);
                o["bytes"] = bytes.LongLength;
            }
            foreach (var child in o.Select(x => x.Value).ToArray()) Refresh(child, work);
        }

        public Task<CompilerAnimationExport> ExportAnimationsAsync(string sourcePath, IReadOnlyList<string> clips, CancellationToken cancellationToken) =>
            throw new NotSupportedException("A motion package never exports animations through the studio.");

        public Task<CompilerBudgetSuggestion> SuggestTriangleBudgetAsync(string name, IReadOnlyList<double> dimensions, CancellationToken cancellationToken) =>
            throw new NotSupportedException("A motion package never asks for a budget.");

        public async Task<CompilerStageRun> RunStageAsync(string stage, string sourcePath, string outputPath, string reportPath,
            CancellationToken cancellationToken, IEnumerable<KeyValuePair<string, string>>? options = null)
        {
            Assert.Equal(MotionPackageExportService.Stage, stage);
            Interlocked.Increment(ref Entered);
            if (HoldBeforeOutputs is { } before) await before.Task.WaitAsync(cancellationToken);
            var request = JsonNode.Parse(await File.ReadAllTextAsync(sourcePath, cancellationToken))!.AsObject();
            lock (Packages) Packages.Add((JsonObject)request.DeepClone());
            if (Refusal is { } refusal) return new CompilerStageRun(false, stage, 1, 0.1, null, null, refusal, []);
            var receiptPath = (string)request["interaction"]!["receipt"]!["path"]!;
            Assert.Equal((string)request["interaction"]!["receipt"]!["sha256"]!, Sha(await File.ReadAllBytesAsync(receiptPath, cancellationToken)));
            var interaction = JsonNode.Parse(await File.ReadAllTextAsync(receiptPath, cancellationToken))!;
            Assert.False(Directory.Exists(outputPath), "a package folder is never written into");

            var clip = request["clip"]!;
            var id = (string)clip["id"]!;
            var curve = (string)clip["weight_curve"]!;
            var work = outputPath + "-work";
            foreach (var folder in new[] { "rig", "clips", "curves", "receipts", "license" }) Directory.CreateDirectory(Path.Combine(work, folder));
            void Text(string relative, string text) => File.WriteAllText(Path.Combine(work, relative), text);
            JsonObject Bind(string relative)
            {
                var bytes = File.ReadAllBytes(Path.Combine(work, relative));
                return new JsonObject { ["path"] = relative, ["sha256"] = Sha(bytes), ["bytes"] = bytes.LongLength };
            }
            Text("rig/skeleton.json", """{"schema":"reference-asset-compiler.animation-skeleton.v1","bones":["Root","RightUpperArm","RightLowerArm","RightHand"],"parents":[-1,0,1,2],"units":"cm","up_axis":"Z","rotation":"xyzw"}""");
            Text("rig/rest-pose.json", """{"schema":"framewright.motion-rest-pose/1","bones":["Root","RightUpperArm","RightLowerArm","RightHand"]}""");
            Text("rig/rig.fbx", "test double rig");
            Text($"clips/{id}.fbx", $"test double clip {id} revision {(int)clip["revision"]!} events {clip["events"]!.ToJsonString()}");
            File.Copy((string)interaction["output"]!["path"]!, Path.Combine(work, "clips", $"{id}.glb"));
            Text($"curves/{id}-{curve}.json", new JsonObject { ["schema"] = "framewright.motion-curve/1", ["name"] = curve, ["clip_id"] = id, ["values"] = new JsonArray(0, 1, 1, 0) }.ToJsonString());
            Text("receipts/build.json", new JsonObject { ["request_id"] = (string)request["request_id"]! }.ToJsonString());
            Text("receipts/provenance.json", request["provenance"]!.ToJsonString());
            var licence = "license/" + Path.GetFileName((string)request["license"]!["evidence"]!["path"]!);
            File.Copy((string)request["license"]!["evidence"]!["path"]!, Path.Combine(work, licence));
            var events = new JsonArray([.. clip["events"]!.AsArray().Select(x => (JsonNode)new JsonObject
            {
                ["name"] = x!["name"]!.DeepClone(), ["kind"] = x["kind"]!.DeepClone(), ["time"] = x["time"]!.DeepClone(),
                ["frame"] = 30.0 * (int)x["time"]!["numerator"]! / (int)x["time"]!["denominator"]!,
                ["time_s"] = (double)(int)x["time"]!["numerator"]! / (int)x["time"]!["denominator"]!,
            })]);
            var manifest = new JsonObject
            {
                ["schema"] = MotionPackageExportService.PackageSchema, ["package_id"] = request["package_id"]!.DeepClone(), ["created"] = request["created"]!.DeepClone(),
                ["producer"] = new JsonObject { ["name"] = "reference-asset-compiler (test double)", ["version"] = "0" },
                ["rig"] = new JsonObject
                {
                    ["skeleton_profile"] = request["skeleton_profile"]!.DeepClone(), ["bone_count"] = 4,
                    ["files"] = new JsonObject { ["skeleton"] = Bind("rig/skeleton.json"), ["rest_pose"] = Bind("rig/rest-pose.json"), ["fbx"] = Bind("rig/rig.fbx") },
                },
                ["clips"] = new JsonArray(new JsonObject
                {
                    ["id"] = id, ["name"] = clip["name"]!.DeepClone(), ["revision"] = clip["revision"]!.DeepClone(), ["frames"] = 61,
                    ["files"] = new JsonObject { ["fbx"] = Bind($"clips/{id}.fbx"), ["glb"] = Bind($"clips/{id}.glb") },
                    ["events"] = events,
                    ["contacts"] = new JsonArray(new JsonObject { ["effector"] = interaction["effector"]!["name"]!.DeepClone(), ["weight_curve"] = curve }),
                    ["curves"] = new JsonArray(new JsonObject { ["name"] = curve, ["path"] = $"curves/{id}-{curve}.json", ["sha256"] = Bind($"curves/{id}-{curve}.json")["sha256"]!.DeepClone(), ["bytes"] = Bind($"curves/{id}-{curve}.json")["bytes"]!.DeepClone() }),
                }),
                ["receipts"] = new JsonArray(Bind("receipts/build.json"), Bind("receipts/provenance.json")),
                ["license"] = new JsonObject { ["id"] = request["license"]!["id"]!.DeepClone(), ["evidence"] = Bind(licence) },
            };
            BeforeManifest?.Invoke(work, manifest);
            // A tamper that changes a file's bytes is still bound to them, so the check that fires is the one under test.
            Refresh(manifest, work);
            Text("motion-package.json", manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            Directory.Move(work, outputPath);
            AfterPackage?.Invoke(outputPath);
            var receipt = new JsonObject
            {
                ["schema"] = MotionPackageExportService.ReceiptSchema, ["operation"] = "motion-package", ["contract_version"] = 1,
                ["request_id"] = request["request_id"]!.DeepClone(),
                ["package"] = new JsonObject
                {
                    ["path"] = outputPath, ["package_id"] = request["package_id"]!.DeepClone(), ["schema"] = MotionPackageExportService.PackageSchema,
                    ["manifest"] = "motion-package.json", ["manifest_sha256"] = Sha(File.ReadAllBytes(Path.Combine(outputPath, "motion-package.json"))),
                },
                ["clip"] = new JsonObject { ["id"] = id, ["name"] = clip["name"]!.DeepClone(), ["revision"] = clip["revision"]!.DeepClone() },
                ["human_approved"] = false, ["production_ready"] = false,
            };
            TamperReceipt?.Invoke(receipt);
            var json = receipt.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(reportPath, json, cancellationToken);
            Interlocked.Increment(ref Written);
            if (HoldAfterOutputs is { } after) await after.Task.WaitAsync(cancellationToken);
            return new CompilerStageRun(true, stage, 0, 0.2, outputPath, json, null, []);
        }
    }
}
