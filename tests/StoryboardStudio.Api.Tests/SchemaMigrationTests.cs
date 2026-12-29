using Microsoft.Data.Sqlite;
using StoryboardStudio.Api.Services;
using StoryboardStudio.Core;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace StoryboardStudio.Api.Tests;

public sealed class SchemaMigrationTests
{
    [Fact]
    public async Task ReadinessFailsWhenTheLatestProductionMigrationIsNotRecorded()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-readiness", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");

        try
        {
            using var factory = new StudioApiFactory(dataRoot, deleteDataRoot: false);
            using var client = factory.CreateClient();
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);

            await using (var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await connection.OpenAsync();
                await using var removeLatestLedgerEntry = connection.CreateCommand();
                removeLatestLedgerEntry.CommandText = "DELETE FROM \"SchemaMigrations\" WHERE \"Id\" = '20260830-ratified-shot-intent-v5';";
                Assert.Equal(1, await removeLatestLedgerEntry.ExecuteNonQueryAsync());
            }

            var response = await client.GetAsync("/health/ready");
            var readiness = await response.Content.ReadFromJsonAsync<RuntimeReadinessSummary>();
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("NotReady", readiness!.Status);
            var database = Assert.Single(readiness.Checks, check => check.Id == "database");
            Assert.Equal("Failed", database.State);
            Assert.Contains("schema migrations", database.Detail, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task DurableGenerationV2UpgradesADatabaseThatAlreadyRecordedV1()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-upgrade", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");

        try
        {
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await baselineClient.GetAsync("/health/ready")).StatusCode);
            }

            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DROP INDEX IF EXISTS "UX_Jobs_ActiveIdempotencyKey";
                    DROP INDEX IF EXISTS "IX_Jobs_IdempotencyKey";
                    DROP INDEX IF EXISTS "IX_Jobs_State_NextAttemptAt_CreatedAt";
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20260830-durable-generation-v2';
                    ALTER TABLE "Jobs" DROP COLUMN "IdempotencyKey";
                    ALTER TABLE "Jobs" DROP COLUMN "LeaseOwner";
                    ALTER TABLE "Jobs" DROP COLUMN "LeaseExpiresAt";
                    ALTER TABLE "Jobs" DROP COLUMN "NextAttemptAt";
                    ALTER TABLE "Jobs" DROP COLUMN "DeliveryCount";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            var columns = new HashSet<string>(StringComparer.Ordinal);
            await using (var inspectColumns = verified.CreateCommand())
            {
                inspectColumns.CommandText = "PRAGMA table_info(\"Jobs\");";
                await using var reader = await inspectColumns.ExecuteReaderAsync();
                while (await reader.ReadAsync()) columns.Add(reader.GetString(1));
            }

            Assert.Contains("IdempotencyKey", columns);
            Assert.Contains("LeaseOwner", columns);
            Assert.Contains("LeaseExpiresAt", columns);
            Assert.Contains("NextAttemptAt", columns);
            Assert.Contains("DeliveryCount", columns);
            Assert.Contains("ResultJson", columns);

            var shotColumns = new HashSet<string>(StringComparer.Ordinal);
            await using (var inspectShotColumns = verified.CreateCommand())
            {
                inspectShotColumns.CommandText = "PRAGMA table_info(\"Shots\");";
                await using var reader = await inspectShotColumns.ExecuteReaderAsync();
                while (await reader.ReadAsync()) shotColumns.Add(reader.GetString(1));
            }
            Assert.Contains("ProductionVideoJobId", shotColumns);
            Assert.Contains("ProductionVideoAssetId", shotColumns);

            var versionColumns = new HashSet<string>(StringComparer.Ordinal);
            await using (var inspectVersionColumns = verified.CreateCommand())
            {
                inspectVersionColumns.CommandText = "PRAGMA table_info(\"ShotVersions\");";
                await using var reader = await inspectVersionColumns.ExecuteReaderAsync();
                while (await reader.ReadAsync()) versionColumns.Add(reader.GetString(1));
            }
            Assert.Contains("ProductionVideoJobId", versionColumns);
            Assert.Contains("ProductionVideoAssetId", versionColumns);
            Assert.Contains("Code", versionColumns);
            Assert.Contains("Title", versionColumns);
            Assert.Contains("Description", versionColumns);
            Assert.Contains("DurationFrames", versionColumns);
            Assert.Contains("Camera", versionColumns);
            Assert.Contains("Action", versionColumns);
            Assert.Contains("VideoFirstFrameCandidateId", versionColumns);
            Assert.Contains("VideoLastFrameCandidateId", versionColumns);

            await using var inspectLedger = verified.CreateCommand();
            inspectLedger.CommandText = """
                SELECT COUNT(*)
                FROM "SchemaMigrations"
                WHERE "Id" IN (
                    '20260830-production-baseline-v1',
                    '20260830-durable-generation-v2',
                    '20260830-audio-generation-v3',
                    '20260830-production-video-binding-v4',
                    '20260830-ratified-shot-intent-v5');
                """;
            Assert.Equal(5L, (long)(await inspectLedger.ExecuteScalarAsync() ?? 0L));

            var safetyCopies = Directory.GetFiles(
                Path.Combine(dataRoot, "schema-backups"),
                "framewright-before-20260830-durable-generation-v2-*.db");
            Assert.Single(safetyCopies);
            Assert.True(File.Exists(safetyCopies[0] + ".sha256"));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }
    [Fact]
    public async Task DirectorProposalApplyV10UpgradesAWorkstationThatAlreadyStagedProposals()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-proposal-apply", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");

        try
        {
            Guid proposalId;
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await baselineClient.GetAsync("/health/ready")).StatusCode);
                using var snapshot = await baselineClient.GetFromJsonAsync<JsonDocument>("/api/studio") ?? throw new InvalidOperationException();
                var shot = snapshot.RootElement.GetProperty("shots")[0];
                var shotId = shot.GetProperty("id").GetGuid();
                using var context = await baselineClient.GetFromJsonAsync<JsonDocument>($"/api/webmcp/director/context?shotId={shotId}") ?? throw new InvalidOperationException();
                var body = new
                {
                    shotId, expectedVersion = shot.GetProperty("version").GetInt32(),
                    creativeDirection = "A direction staged before the upgrade.", rationale = "Migration proof.",
                    desiredMediaType = "image", authorityIds = Array.Empty<string>(), noteIds = Array.Empty<Guid>(),
                    preservedConstraints = Array.Empty<string>(),
                    observedStateToken = context.RootElement.GetProperty("data").GetProperty("stateToken").GetString(),
                    idempotencyKey = Guid.NewGuid().ToString("N")
                };
                var response = await baselineClient.PostAsJsonAsync("/api/webmcp/proposals", body);
                response.EnsureSuccessStatusCode();
                using var created = await response.Content.ReadFromJsonAsync<JsonDocument>() ?? throw new InvalidOperationException();
                proposalId = created.RootElement.GetProperty("data").GetProperty("id").GetGuid();
            }

            // Reproduce a workstation that recorded v9 and never saw v10.
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20260919-director-proposal-apply-v10';
                    ALTER TABLE "ShotRevisionProposals" DROP COLUMN "AppliedAt";
                    ALTER TABLE "ShotRevisionProposals" DROP COLUMN "ObservedStateToken";
                    ALTER TABLE "ShotRevisionProposals" DROP COLUMN "PreservedConstraintsJson";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
                using var proposals = await upgradedClient.GetFromJsonAsync<JsonDocument>("/api/webmcp/proposals") ?? throw new InvalidOperationException();
                var survivor = proposals.RootElement.GetProperty("data").EnumerateArray()
                    .Single(x => x.GetProperty("id").GetGuid() == proposalId);
                Assert.Equal("A direction staged before the upgrade.", survivor.GetProperty("creativeDirection").GetString());
                Assert.Equal(0, survivor.GetProperty("preservedConstraints").GetArrayLength());
                Assert.Equal(JsonValueKind.Null, survivor.GetProperty("appliedAt").ValueKind);
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            var columns = new HashSet<string>(StringComparer.Ordinal);
            await using (var inspect = verified.CreateCommand())
            {
                inspect.CommandText = "PRAGMA table_info(\"ShotRevisionProposals\");";
                await using var reader = await inspect.ExecuteReaderAsync();
                while (await reader.ReadAsync()) columns.Add(reader.GetString(1));
            }
            Assert.Contains("AppliedAt", columns);
            Assert.Contains("ObservedStateToken", columns);
            Assert.Contains("PreservedConstraintsJson", columns);

            await using var ledger = verified.CreateCommand();
            ledger.CommandText = "SELECT COUNT(*) FROM \"SchemaMigrations\" WHERE \"Id\" = '20260919-director-proposal-apply-v10';";
            Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task CharacterNotesV39KeepsTheNotesThatWereThereAndTakesNewOnes()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-character-notes", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        try
        {
            Guid assetId;
            using (var before = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = before.CreateClient())
            {
                assetId = (await AssetUploads.ImageAsync(client, "before-character-notes.png")).Id;
                (await client.PostAsJsonAsync($"/api/assets/{assetId}/review-notes", new CreateAssetReviewNoteRequest(.4, .6, "Pinned before."))).EnsureSuccessStatusCode();
            }
            await using (var legacy = new SqliteConnection($"Data Source={Path.Combine(dataRoot, "test.db")};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261228-character-notes-v39';
                    ALTER TABLE "AssetReviewNotes" DROP COLUMN "Context";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }
            using (var after = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var client = after.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
                var pin = Assert.Single(await client.GetFromJsonAsync<AssetReviewNoteSummary[]>($"/api/assets/{assetId}/review-notes") ?? []);
                Assert.Equal(("Pinned before.", .4), (pin.Body, pin.X));
                (await client.PostAsJsonAsync($"/api/assets/{assetId}/review-notes", new CreateAssetReviewNoteRequest(.1, .2, "Pinned after."))).EnsureSuccessStatusCode();
            }
            Assert.Single(Directory.GetFiles(Path.Combine(dataRoot, "schema-backups"), "framewright-before-20261228-character-notes-v39-*.db"));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task AssetReviewV21UpgradesALibraryThatAlreadyHasAssetsAndImageNotes()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-asset-review", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");

        try
        {
            Guid assetId;
            Guid noteId;
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                var asset = await AssetUploads.ImageAsync(baselineClient, "before-review-decisions.png");
                assetId = asset.Id;
                var note = await baselineClient.PostAsJsonAsync($"/api/assets/{assetId}/review-notes",
                    new CreateAssetReviewNoteRequest(.4, .6, "Pinned before decisions existed."));
                note.EnsureSuccessStatusCode();
                using var created = await note.Content.ReadFromJsonAsync<JsonDocument>() ?? throw new InvalidOperationException();
                noteId = created.RootElement.GetProperty("id").GetGuid();
            }

            // Reproduce a workstation that recorded v20 and never saw v21.
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261004-asset-review-decisions-v21';
                    ALTER TABLE "Assets" DROP COLUMN "ReviewDecision";
                    ALTER TABLE "Assets" DROP COLUMN "ReviewNote";
                    ALTER TABLE "Assets" DROP COLUMN "ReviewDecidedAt";
                    ALTER TABLE "Assets" DROP COLUMN "ReviewAnswersAssetId";
                    ALTER TABLE "Assets" DROP COLUMN "ReviewAnswersNote";
                    ALTER TABLE "AssetReviewNotes" DROP COLUMN "Anchor";
                    ALTER TABLE "AssetReviewNotes" DROP COLUMN "TimeSeconds";
                    ALTER TABLE "AssetReviewNotes" DROP COLUMN "ViewYaw";
                    ALTER TABLE "AssetReviewNotes" DROP COLUMN "ViewPitch";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
                // Nobody could decide anything before, so everything is Pending.
                var assets = await upgradedClient.GetFromJsonAsync<AssetSummary[]>("/api/assets") ?? throw new InvalidOperationException();
                var survivor = assets.Single(asset => asset.Id == assetId);
                Assert.Equal(AssetReviewDecision.Pending, survivor.ReviewDecision);
                Assert.Equal("", survivor.ReviewNote);
                Assert.Null(survivor.ReviewAnswersAssetId);
                // Every note there was an image pin, and still is.
                var notes = await upgradedClient.GetFromJsonAsync<AssetReviewNoteSummary[]>($"/api/assets/{assetId}/review-notes")
                    ?? throw new InvalidOperationException();
                var pin = Assert.Single(notes, note => note.Id == noteId);
                Assert.Equal(AssetReviewNoteAnchors.Point, pin.Anchor);
                Assert.Equal(.4, pin.X);
                // And the upgraded library can be decided about at once.
                var approved = await upgradedClient.PostAsJsonAsync($"/api/assets/{assetId}/review",
                    new SetAssetReviewDecisionRequest(AssetReviewDecision.Approved, null));
                Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            await using var ledger = verified.CreateCommand();
            ledger.CommandText = "SELECT COUNT(*) FROM \"SchemaMigrations\" WHERE \"Id\" = '20261004-asset-review-decisions-v21';";
            Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task PersonStandInV22UpgradesAWorkstationWhoseScenesHaveNoPoseColumn()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-person", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");
        var camera = new SceneCameraSummary(0.9, 0.42, 6, [0, 0.5, 0], 38);
        var lighting = new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4);

        try
        {
            Guid sceneId;
            var boxId = Guid.NewGuid();
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                var created = await baselineClient.PostAsJsonAsync("/api/scenes", new { name = "Before people" });
                created.EnsureSuccessStatusCode();
                sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
                (await baselineClient.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Before people", camera, lighting,
                    [new SaveSceneInstanceRequest(boxId, null, "Crate", [0, 0.5, 0], [0, 0, 0], [1, 1, 1], new ScenePlaceholderSummary("Box", [1, 1, 1]))])))
                    .EnsureSuccessStatusCode();
            }

            // Reproduce a workstation that recorded v21 and never saw v22.
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261008-person-stand-in-pose-v22';
                    ALTER TABLE "SceneInstances" DROP COLUMN "PlaceholderPose";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
                // The existing stand-in is untouched and has no pose.
                var scene = (await upgradedClient.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                var crate = Assert.Single(scene.Instances);
                Assert.Equal(boxId, crate.Id);
                Assert.Equal("Box", crate.Placeholder!.Shape);
                Assert.Null(crate.Placeholder.Pose);
                // And the upgraded scene takes a posed person at once.
                var saved = await upgradedClient.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, scene.Name, camera, lighting,
                [
                    new SaveSceneInstanceRequest(boxId, null, "Crate", [0, 0.5, 0], [0, 0, 0], [1, 1, 1], new ScenePlaceholderSummary("Box", [1, 1, 1])),
                    new SaveSceneInstanceRequest(Guid.NewGuid(), null, "Porter", [1, 0.875, 0], [0, 0, 0], [1, 1, 1], new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Kneeling")),
                ]));
                Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
                var reopened = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
                Assert.Equal("Kneeling", Assert.Single(reopened.Instances, x => x.Name == "Porter").Placeholder!.Pose);
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            await using var ledger = verified.CreateCommand();
            ledger.CommandText = "SELECT COUNT(*) FROM \"SchemaMigrations\" WHERE \"Id\" = '20261008-person-stand-in-pose-v22';";
            Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
            // The upgrade kept a recoverable copy of the database it changed.
            Assert.NotEmpty(Directory.EnumerateFiles(dataRoot, "*person-stand-in-pose-v22*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ImageCardV23UpgradesAWorkstationWhoseScenesCannotHoldCards()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-card", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");
        var camera = new SceneCameraSummary(0.9, 0.42, 6, [0, 0.5, 0], 38);
        var lighting = new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4);
        var porter = new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Seated");

        try
        {
            Guid sceneId;
            var personId = Guid.NewGuid();
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                var created = await baselineClient.PostAsJsonAsync("/api/scenes", new { name = "Before cards" });
                created.EnsureSuccessStatusCode();
                sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
                (await baselineClient.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Before cards", camera, lighting,
                    [new SaveSceneInstanceRequest(personId, null, "Porter", [0, 0.875, 0], [0, 0, 0], [1, 1, 1], porter)])))
                    .EnsureSuccessStatusCode();
            }

            // Reproduce a workstation that recorded v22 and never saw v23.
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261008-image-card-stand-in-v23';
                    ALTER TABLE "SceneInstances" DROP COLUMN "PlaceholderImageAssetId";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
                // The person from before keeps its pose and shows no picture.
                var scene = (await upgradedClient.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                var existing = Assert.Single(scene.Instances);
                Assert.Equal("Seated", existing.Placeholder!.Pose);
                Assert.Null(existing.Placeholder.ImageAssetId);
                // And the upgraded scene takes a card at once.
                var image = await AssetUploads.ImageAsync(upgradedClient, "after-cards.png");
                var saved = await upgradedClient.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, scene.Name, camera, lighting,
                [
                    new SaveSceneInstanceRequest(personId, null, "Porter", [0, 0.875, 0], [0, 0, 0], [1, 1, 1], porter),
                    new SaveSceneInstanceRequest(Guid.NewGuid(), null, "Backdrop", [0, 1, -3], [0, 0, 0], [1, 1, 1],
                        new ScenePlaceholderSummary("Card", [4, 2, 0.01], ImageAssetId: image.Id)),
                ]));
                Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
                var reopened = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
                Assert.Equal(image.Id, Assert.Single(reopened.Instances, x => x.Name == "Backdrop").Placeholder!.ImageAssetId);
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            await using var ledger = verified.CreateCommand();
            ledger.CommandText = "SELECT COUNT(*) FROM \"SchemaMigrations\" WHERE \"Id\" = '20261008-image-card-stand-in-v23';";
            Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
            Assert.NotEmpty(Directory.EnumerateFiles(dataRoot, "*image-card-stand-in-v23*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task BlockoutPersonCardV24UpgradesAWorkstationWhosePlansCannotHoldPosesOrCards()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-blockout-standins", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");

        try
        {
            Guid oldPlanId;
            AssetSummary reference;
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                reference = await AssetUploads.ImageAsync(baselineClient, "before-v24-reference.png");
                var staged = await baselineClient.PostAsJsonAsync("/api/webmcp/scene-blockouts", new
                {
                    referenceAssetId = reference.Id, observedReferenceHash = reference.ContentHash,
                    title = "Before v24", summary = "A plan staged before plans could hold people or cards.",
                    items = new object[] { new { role = "Crate", shape = "Box", size = (double[])[1d, 1d, 1d] } },
                    idempotencyKey = "before-v24",
                });
                staged.EnsureSuccessStatusCode();
                using var envelope = (await staged.Content.ReadFromJsonAsync<JsonDocument>())!;
                oldPlanId = envelope.RootElement.GetProperty("data").GetProperty("id").GetGuid();
            }

            // Reproduce a workstation that recorded v23 and never saw v24.
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261008-blockout-person-and-card-v24';
                    ALTER TABLE "SceneBlockoutItems" DROP COLUMN "PlaceholderPose";
                    ALTER TABLE "SceneBlockoutItems" DROP COLUMN "PlaceholderImageAssetId";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
                // The plan from before keeps its box, which has no pose and no picture.
                using var oldPlan = (await upgradedClient.GetFromJsonAsync<JsonDocument>($"/api/scene-blockouts/{oldPlanId}"))!;
                var crate = Assert.Single(oldPlan.RootElement.GetProperty("items").EnumerateArray().ToArray()).GetProperty("placeholder");
                Assert.Equal("Box", crate.GetProperty("shape").GetString());
                Assert.False(crate.TryGetProperty("pose", out _));
                Assert.False(crate.TryGetProperty("imageAssetId", out _));

                // And the upgraded workstation stages and builds a posed person and a card at once.
                var picture = await AssetUploads.ImageAsync(upgradedClient, "after-v24-picture.png");
                var staged = await upgradedClient.PostAsJsonAsync("/api/webmcp/scene-blockouts", new
                {
                    referenceAssetId = reference.Id, observedReferenceHash = reference.ContentHash,
                    title = "After v24", summary = "A seated figure in front of a picture.",
                    items = new object[]
                    {
                        new { role = "Sitter", shape = "Person", size = (double[])[0.5, 1.75, 0.3], pose = "Seated" },
                        new { role = "Backdrop", shape = "Card", size = (double[])[4d, 2d, 0.01], imageAssetId = picture.Id },
                    },
                    idempotencyKey = "after-v24",
                });
                staged.EnsureSuccessStatusCode();
                using var envelope = (await staged.Content.ReadFromJsonAsync<JsonDocument>())!;
                Assert.True(envelope.RootElement.GetProperty("ok").GetBoolean());
                var planId = envelope.RootElement.GetProperty("data").GetProperty("id").GetGuid();
                var built = await upgradedClient.PostAsJsonAsync($"/api/scene-blockouts/{planId}/apply", new { sceneName = "After v24" });
                Assert.Equal(HttpStatusCode.OK, built.StatusCode);
                var scene = (await built.Content.ReadFromJsonAsync<SceneSummary>())!;
                Assert.Equal("Seated", Assert.Single(scene.Instances, x => x.Name == "Sitter").Placeholder!.Pose);
                Assert.Equal(picture.Id, Assert.Single(scene.Instances, x => x.Name == "Backdrop").Placeholder!.ImageAssetId);
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            await using var ledger = verified.CreateCommand();
            ledger.CommandText = "SELECT COUNT(*) FROM \"SchemaMigrations\" WHERE \"Id\" = '20261008-blockout-person-and-card-v24';";
            Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
            Assert.NotEmpty(Directory.EnumerateFiles(dataRoot, "*blockout-person-and-card-v24*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task StandInCastV28UpgradesAWorkstationWhoseStandInsCannotBeCast()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-cast", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");
        var camera = new SceneCameraSummary(0.9, 0.42, 6, [0, 0.5, 0], 38);
        var lighting = new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4);
        var porter = new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Seated");

        try
        {
            Guid sceneId;
            Guid imageId;
            var personId = Guid.NewGuid();
            var cardId = Guid.NewGuid();
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                imageId = (await AssetUploads.ImageAsync(baselineClient, "before-cast.png")).Id;
                var created = await baselineClient.PostAsJsonAsync("/api/scenes", new { name = "Before casting" });
                created.EnsureSuccessStatusCode();
                sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
                (await baselineClient.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Before casting", camera, lighting,
                [
                    new SaveSceneInstanceRequest(personId, null, "Porter", [0, 0.875, 0], [0, 0, 0], [1, 1, 1], porter),
                    new SaveSceneInstanceRequest(cardId, null, "Backdrop", [0, 1, -3], [0, 0, 0], [1, 1, 1],
                        new ScenePlaceholderSummary("Card", [4, 2, 0.01], ImageAssetId: imageId)),
                ]))).EnsureSuccessStatusCode();
            }

            // Reproduce a workstation that recorded v27 and never saw v28.
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261210-stand-in-cast-v28';
                    ALTER TABLE "SceneInstances" DROP COLUMN "PlaceholderIdentityMode";
                    ALTER TABLE "SceneInstances" DROP COLUMN "PlaceholderCharacterReferenceId";
                    ALTER TABLE "SceneInstances" DROP COLUMN "PlaceholderWardrobeReferenceId";
                    ALTER TABLE "SceneInstances" DROP COLUMN "PlaceholderCardRole";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
                // The person and card from before come back uncast and kept.
                var scene = (await upgradedClient.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                var person = Assert.Single(scene.Instances, x => x.Id == personId).Placeholder!;
                Assert.Equal("Seated", person.Pose);
                Assert.Null(person.IdentityMode);
                Assert.Null(person.CharacterReferenceId);
                Assert.Null(person.WardrobeReferenceId);
                Assert.Null(Assert.Single(scene.Instances, x => x.Id == cardId).Placeholder!.CardRole);

                // And the upgraded scene can be cast at once.
                var authority = await upgradedClient.PostAsJsonAsync("/api/references", new CreateReferenceRequest(
                    "Porter", "Character", "The harbour porter.", "Same face in every shot.", "#8ea6cc"));
                authority.EnsureSuccessStatusCode();
                var characterId = (await authority.Content.ReadFromJsonAsync<ReferenceSummary>())!.Id;
                var saved = await upgradedClient.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, scene.Name, camera, lighting,
                [
                    new SaveSceneInstanceRequest(personId, null, "Porter", [0, 0.875, 0], [0, 0, 0], [1, 1, 1],
                        porter with { IdentityMode = "Exact character", CharacterReferenceId = characterId }),
                    new SaveSceneInstanceRequest(cardId, null, "Backdrop", [0, 1, -3], [0, 0, 0], [1, 1, 1],
                        new ScenePlaceholderSummary("Card", [4, 2, 0.01], ImageAssetId: imageId, CardRole: "Replace")),
                ]));
                Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
                var reopened = (await saved.Content.ReadFromJsonAsync<SceneSummary>())!;
                Assert.Equal(characterId, Assert.Single(reopened.Instances, x => x.Id == personId).Placeholder!.CharacterReferenceId);
                Assert.Equal("Replace", Assert.Single(reopened.Instances, x => x.Id == cardId).Placeholder!.CardRole);
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            await using var ledger = verified.CreateCommand();
            ledger.CommandText = "SELECT COUNT(*) FROM \"SchemaMigrations\" WHERE \"Id\" = '20261210-stand-in-cast-v28';";
            Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
            Assert.NotEmpty(Directory.EnumerateFiles(dataRoot, "*stand-in-cast-v28*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task BlockoutPlanCastV29UpgradesAWorkstationWhosePlansCannotCast()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-plan-cast", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        try
        {
            Guid planId;
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                var reference = await AssetUploads.ImageAsync(baselineClient, "before-plan-cast.png");
                var proposed = await baselineClient.PostAsJsonAsync("/api/webmcp/scene-blockouts", new
                {
                    referenceAssetId = reference.Id, observedReferenceHash = reference.ContentHash,
                    title = "Before plan casting", summary = "A porter read off the reference.",
                    items = new object[] { new { role = "Porter", shape = "Person", size = (double[])[0.5, 1.75, 0.3], pose = "Seated" } },
                    idempotencyKey = "before-plan-cast",
                });
                proposed.EnsureSuccessStatusCode();
                using var envelope = (await proposed.Content.ReadFromJsonAsync<JsonDocument>())!;
                Assert.True(envelope.RootElement.GetProperty("ok").GetBoolean());
                planId = envelope.RootElement.GetProperty("data").GetProperty("id").GetGuid();
            }

            // Reproduce a workstation that recorded v28 and never saw v29.
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261210-blockout-plan-cast-v29';
                    ALTER TABLE "SceneBlockoutItems" DROP COLUMN "PlaceholderIdentityMode";
                    ALTER TABLE "SceneBlockoutItems" DROP COLUMN "PlaceholderCharacterReferenceId";
                    ALTER TABLE "SceneBlockoutItems" DROP COLUMN "PlaceholderWardrobeReferenceId";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
                // The plan from before comes back with its porter uncast and seated.
                var plan = (await upgradedClient.GetFromJsonAsync<SceneBlockoutPlanSummary>($"/api/scene-blockouts/{planId}", web))!;
                var porter = Assert.Single(plan.Items).Placeholder!;
                Assert.Equal("Seated", porter.Pose);
                Assert.Null(porter.IdentityMode);
                Assert.Null(porter.CharacterReferenceId);
                Assert.Null(porter.WardrobeReferenceId);

                // It still builds, and a new plan can cast at once.
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.PostAsJsonAsync($"/api/scene-blockouts/{planId}/apply", new { sceneName = "Porter" })).StatusCode);
                var authority = await upgradedClient.PostAsJsonAsync("/api/references", new CreateReferenceRequest(
                    "Porter", "Character", "The harbour porter.", "Same face in every shot.", "#8ea6cc"));
                authority.EnsureSuccessStatusCode();
                var characterId = (await authority.Content.ReadFromJsonAsync<ReferenceSummary>())!.Id;
                var reference = await AssetUploads.ImageAsync(upgradedClient, "after-plan-cast.png");
                var cast = await upgradedClient.PostAsJsonAsync("/api/webmcp/scene-blockouts", new
                {
                    referenceAssetId = reference.Id, observedReferenceHash = reference.ContentHash,
                    title = "After plan casting", summary = "The same porter, cast.",
                    items = new object[] { new { role = "Porter", shape = "Person", size = (double[])[0.5, 1.75, 0.3], identityMode = "Exact character", characterReferenceId = characterId } },
                    idempotencyKey = "after-plan-cast",
                });
                cast.EnsureSuccessStatusCode();
                using var envelope = (await cast.Content.ReadFromJsonAsync<JsonDocument>())!;
                Assert.True(envelope.RootElement.GetProperty("ok").GetBoolean(), envelope.RootElement.GetProperty("message").GetString());
                Assert.Equal(characterId, envelope.RootElement.GetProperty("data").GetProperty("items")[0].GetProperty("placeholder").GetProperty("characterReferenceId").GetString());
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            await using var ledger = verified.CreateCommand();
            ledger.CommandText = "SELECT COUNT(*) FROM \"SchemaMigrations\" WHERE \"Id\" = '20261210-blockout-plan-cast-v29';";
            Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
            Assert.NotEmpty(Directory.EnumerateFiles(dataRoot, "*blockout-plan-cast-v29*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }

    [Fact]
    public async Task StandInJointsV30UpgradesAWorkstationWhosePeopleCannotHoldACustomPose()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "framewright-schema-joints", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        var databasePath = Path.Combine(dataRoot, "test.db");
        var camera = new SceneCameraSummary(0.9, 0.42, 6, [0, 0.5, 0], 38);
        var lighting = new SceneEnvironmentSummary(2.2, 0.8, 0.9, 1.4);
        var porter = new ScenePlaceholderSummary("Person", [0.5, 1.75, 0.3], "Seated");

        try
        {
            Guid sceneId;
            var personId = Guid.NewGuid();
            using (var baselineFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var baselineClient = baselineFactory.CreateClient())
            {
                var created = await baselineClient.PostAsJsonAsync("/api/scenes", new { name = "Before joints" });
                created.EnsureSuccessStatusCode();
                sceneId = (await created.Content.ReadFromJsonAsync<SceneSummary>())!.Id;
                (await baselineClient.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(1, "Before joints", camera, lighting,
                [
                    new SaveSceneInstanceRequest(personId, null, "Porter", [0, 0.875, 0], [0, 0, 0], [1, 1, 1], porter),
                ]))).EnsureSuccessStatusCode();
            }

            // Reproduce a workstation that recorded v29 and never saw v30.
            await using (var legacy = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await legacy.OpenAsync();
                await using var downgrade = legacy.CreateCommand();
                downgrade.CommandText = """
                    DELETE FROM "SchemaMigrations" WHERE "Id" = '20261210-stand-in-joint-pose-v30';
                    ALTER TABLE "SceneInstances" DROP COLUMN "PlaceholderJointsJson";
                    """;
                await downgrade.ExecuteNonQueryAsync();
            }

            using (var upgradedFactory = new StudioApiFactory(dataRoot, deleteDataRoot: false))
            using (var upgradedClient = upgradedFactory.CreateClient())
            {
                Assert.Equal(HttpStatusCode.OK, (await upgradedClient.GetAsync("/health/ready")).StatusCode);
                // The porter from before comes back seated, as a preset.
                var scene = (await upgradedClient.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                var person = Assert.Single(scene.Instances, x => x.Id == personId).Placeholder!;
                Assert.Equal("Seated", person.Pose);
                Assert.Null(person.Joints);

                // And the upgraded figure can be posed joint by joint at once.
                var joints = PersonPose.Joints.ToDictionary(x => x, x => PersonPose.PresetTurn("Seated", x).ToArray());
                joints["neck"] = [0, 0.6, 0];
                var saved = await upgradedClient.PutAsJsonAsync($"/api/scenes/{sceneId}", new SaveSceneRequest(scene.Version, scene.Name, camera, lighting,
                [
                    new SaveSceneInstanceRequest(personId, null, "Porter", [0, 0.875, 0], [0, 0, 0], [1, 1, 1], porter with { Joints = joints }),
                ]));
                Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
                var reopened = (await upgradedClient.GetFromJsonAsync<SceneSummary>($"/api/scenes/{sceneId}"))!;
                Assert.Equal([0, 0.6, 0], Assert.Single(reopened.Instances).Placeholder!.Joints!["neck"]);
            }

            await using var verified = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
            await verified.OpenAsync();
            await using var ledger = verified.CreateCommand();
            ledger.CommandText = "SELECT COUNT(*) FROM \"SchemaMigrations\" WHERE \"Id\" = '20261210-stand-in-joint-pose-v30';";
            Assert.Equal(1L, (long)(await ledger.ExecuteScalarAsync() ?? 0L));
            Assert.NotEmpty(Directory.EnumerateFiles(dataRoot, "*stand-in-joint-pose-v30*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }
}
