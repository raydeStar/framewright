using Microsoft.EntityFrameworkCore;
using StoryboardStudio.Api.Services;

namespace StoryboardStudio.Api.Persistence;

public sealed class StudioDbContext(DbContextOptions<StudioDbContext> options, IProjectScope scope, AssetEventHub? events = null) : DbContext(options)
{
    /// <summary>
    /// The project every scoped read is filtered to.
    ///
    /// EF re-evaluates this per query and passes it as a parameter, so one context
    /// instance still honours a rebind. Exposed as a property rather than captured
    /// in the filter closure for exactly that reason.
    /// </summary>
    public Guid ActiveProjectId => scope.ProjectId;

    public DbSet<ShotRecord> Shots => Set<ShotRecord>();
    public DbSet<CommentRecord> Comments => Set<CommentRecord>();
    public DbSet<AssetReviewNoteRecord> AssetReviewNotes => Set<AssetReviewNoteRecord>();
    public DbSet<ShotVisualAuditRecord> ShotVisualAudits => Set<ShotVisualAuditRecord>();
    public DbSet<JobRecord> Jobs => Set<JobRecord>();
    public DbSet<ShotVersionRecord> ShotVersions => Set<ShotVersionRecord>();
    public DbSet<AuditEventRecord> AuditEvents => Set<AuditEventRecord>();
    public DbSet<SketchDocumentRecord> SketchDocuments => Set<SketchDocumentRecord>();
    public DbSet<PosePresetRecord> PosePresets => Set<PosePresetRecord>();
    public DbSet<GenerationManifestRecord> GenerationManifests => Set<GenerationManifestRecord>();
    public DbSet<AssetRecord> Assets => Set<AssetRecord>();
    public DbSet<AssetCollectionRecord> AssetCollections => Set<AssetCollectionRecord>();
    public DbSet<AssetPlacementRecord> AssetPlacements => Set<AssetPlacementRecord>();
    public DbSet<ReferenceRecord> References => Set<ReferenceRecord>();
    public DbSet<ReferenceVersionRecord> ReferenceVersions => Set<ReferenceVersionRecord>();
    public DbSet<CandidateVersionRecord> CandidateVersions => Set<CandidateVersionRecord>();
    public DbSet<FrameMarkupRecord> FrameMarkups => Set<FrameMarkupRecord>();
    public DbSet<TimelineClipRecord> TimelineClips => Set<TimelineClipRecord>();
    public DbSet<VoiceProfileRecord> VoiceProfiles => Set<VoiceProfileRecord>();
    public DbSet<ProjectRecord> Projects => Set<ProjectRecord>();
    public DbSet<LibraryAuthorityRecord> LibraryAuthorities => Set<LibraryAuthorityRecord>();
    public DbSet<LibraryAuthorityVersionRecord> LibraryAuthorityVersions => Set<LibraryAuthorityVersionRecord>();
    public DbSet<ShotRevisionProposalRecord> ShotRevisionProposals => Set<ShotRevisionProposalRecord>();
    public DbSet<MusicCompositionRecord> MusicCompositions => Set<MusicCompositionRecord>();
    public DbSet<MusicCompositionRevisionRecord> MusicCompositionRevisions => Set<MusicCompositionRevisionRecord>();
    public DbSet<MusicRenderRecord> MusicRenders => Set<MusicRenderRecord>();
    public DbSet<SceneRecord> Scenes => Set<SceneRecord>();
    public DbSet<SceneInstanceRecord> SceneInstances => Set<SceneInstanceRecord>();
    public DbSet<SceneAnnotationRecord> SceneAnnotations => Set<SceneAnnotationRecord>();
    public DbSet<SceneProposalRecord> SceneProposals => Set<SceneProposalRecord>();
    public DbSet<SceneBlockoutPlanRecord> SceneBlockoutPlans => Set<SceneBlockoutPlanRecord>();
    public DbSet<SceneBlockoutItemRecord> SceneBlockoutItems => Set<SceneBlockoutItemRecord>();
    public DbSet<SceneShotBindingRecord> SceneShotBindings => Set<SceneShotBindingRecord>();
    public DbSet<VideoGuideExportRecord> VideoGuideExports => Set<VideoGuideExportRecord>();
    public DbSet<VideoTakeImportRecord> VideoTakeImports => Set<VideoTakeImportRecord>();
    public DbSet<ScenePerformanceRecord> ScenePerformances => Set<ScenePerformanceRecord>();
    public DbSet<ScenePerformanceRevisionRecord> ScenePerformanceRevisions => Set<ScenePerformanceRevisionRecord>();
    public DbSet<HostedVideoApprovalRecord> HostedVideoApprovals => Set<HostedVideoApprovalRecord>();
    public DbSet<HostedProviderFileRecord> HostedProviderFiles => Set<HostedProviderFileRecord>();
    public DbSet<HostedVideoRunRecord> HostedVideoRuns => Set<HostedVideoRunRecord>();
    public DbSet<ScenePerformanceProposalRecord> ScenePerformanceProposals => Set<ScenePerformanceProposalRecord>();
    public DbSet<MotionCandidateRecord> MotionCandidates => Set<MotionCandidateRecord>();
    public DbSet<MotionPackageExportRecord> MotionPackageExports => Set<MotionPackageExportRecord>();
    public DbSet<SfxReviewRecord> SfxReviews => Set<SfxReviewRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ShotRecord>().HasKey(x => x.Id);
        // Widened from Code alone: a second project must be able to hold its own
        // SH-010. The same applies to VoiceProfiles.Name below.
        modelBuilder.Entity<ShotRecord>().HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
        modelBuilder.Entity<CommentRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<CommentRecord>().HasIndex(x => new { x.ShotId, x.Version });
        modelBuilder.Entity<AssetReviewNoteRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<AssetReviewNoteRecord>().HasIndex(x => new { x.AssetId, x.CreatedAt });
        // One decision per sound name in a project; MOSS names are unique
        // without regard to case, so the index is too.
        modelBuilder.Entity<SfxReviewRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SfxReviewRecord>().Property(x => x.SoundName).UseCollation("NOCASE");
        modelBuilder.Entity<SfxReviewRecord>().HasIndex(x => new { x.ProjectId, x.SoundName }).IsUnique();
        modelBuilder.Entity<ShotVisualAuditRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<ShotVisualAuditRecord>().HasIndex(x => new { x.ShotId, x.ShotVersion, x.AssetId, x.ContractHash });
        modelBuilder.Entity<JobRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<JobRecord>().HasIndex(x => x.CreatedAt);
        modelBuilder.Entity<JobRecord>().HasIndex(x => x.ManifestId);
        modelBuilder.Entity<JobRecord>().HasIndex(x => new { x.State, x.NextAttemptAt, x.CreatedAt });
        modelBuilder.Entity<JobRecord>().HasIndex(x => x.IdempotencyKey);
        modelBuilder.Entity<ShotVersionRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<ShotVersionRecord>().HasIndex(x => new { x.ShotId, x.Version }).IsUnique();
        modelBuilder.Entity<AuditEventRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<AuditEventRecord>().HasIndex(x => x.CreatedAt);
        modelBuilder.Entity<SketchDocumentRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SketchDocumentRecord>().HasIndex(x => x.ShotId).IsUnique();
        modelBuilder.Entity<SketchDocumentRecord>().Property(x => x.Revision).IsConcurrencyToken();
        modelBuilder.Entity<PosePresetRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<PosePresetRecord>().Property(x => x.Name).UseCollation("NOCASE");
        modelBuilder.Entity<PosePresetRecord>().HasIndex(x => new { x.ProjectId, x.Name }).IsUnique();
        modelBuilder.Entity<GenerationManifestRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<GenerationManifestRecord>().HasIndex(x => new { x.ShotId, x.CreatedAt });
        // The same immutable request can be carried into a separately imported
        // project. Its hash is unique within that project, not across the whole
        // workstation.
        modelBuilder.Entity<GenerationManifestRecord>().HasIndex(x => new { x.ProjectId, x.ManifestHash }).IsUnique();
        modelBuilder.Entity<AssetRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<AssetRecord>().HasIndex(x => new { x.ProjectId, x.ContentHash }).IsUnique();
        modelBuilder.Entity<AssetRecord>().HasIndex(x => new { x.RevisionFamilyId, x.RevisionNumber });
        modelBuilder.Entity<AssetCollectionRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<AssetCollectionRecord>().HasIndex(x => new { x.ProjectId, x.Name }).IsUnique();
        modelBuilder.Entity<AssetPlacementRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<AssetPlacementRecord>().HasIndex(x => new { x.AssetId, x.ShotId, x.Role }).IsUnique();
        // Reference ids are readable slugs ("ennix"), so identity has to be
        // per-project or two projects can never both hold a character of that
        // name. Versions key off the same pair for the same reason.
        modelBuilder.Entity<ReferenceRecord>().HasKey(x => new { x.ProjectId, x.Id });
        modelBuilder.Entity<ReferenceRecord>().HasIndex(x => new { x.ProjectId, x.Name }).IsUnique();
        modelBuilder.Entity<ReferenceVersionRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<ReferenceVersionRecord>().HasIndex(x => new { x.ProjectId, x.ReferenceId, x.Version }).IsUnique();
        modelBuilder.Entity<CandidateVersionRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<CandidateVersionRecord>().HasIndex(x => new { x.ShotId, x.Version }).IsUnique();
        modelBuilder.Entity<FrameMarkupRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<FrameMarkupRecord>().HasIndex(x => new { x.ShotId, x.Version }).IsUnique();
        modelBuilder.Entity<FrameMarkupRecord>().Property(x => x.Revision).IsConcurrencyToken();
        modelBuilder.Entity<TimelineClipRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<TimelineClipRecord>().HasIndex(x => new { x.Track, x.StartFrame });
        modelBuilder.Entity<TimelineClipRecord>().Property(x => x.UpdatedAt).IsConcurrencyToken();
        modelBuilder.Entity<VoiceProfileRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<VoiceProfileRecord>().HasIndex(x => new { x.ProjectId, x.Name }).IsUnique();
        modelBuilder.Entity<ProjectRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<ProjectRecord>().Property(x => x.UpdatedAt).IsConcurrencyToken();
        modelBuilder.Entity<LibraryAuthorityRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<LibraryAuthorityRecord>().HasIndex(x => x.Slug).IsUnique();
        modelBuilder.Entity<LibraryAuthorityRecord>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<LibraryAuthorityRecord>().Property(x => x.UpdatedAt).IsConcurrencyToken();
        modelBuilder.Entity<LibraryAuthorityVersionRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<LibraryAuthorityVersionRecord>().HasIndex(x => new { x.LibraryAuthorityId, x.Version }).IsUnique();
        modelBuilder.Entity<ShotRevisionProposalRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<ShotRevisionProposalRecord>().HasIndex(x => new { x.ProjectId, x.IdempotencyKey }).IsUnique();
        modelBuilder.Entity<ShotRevisionProposalRecord>().HasIndex(x => new { x.ShotId, x.State, x.CreatedAtUnixMs });
        modelBuilder.Entity<MusicCompositionRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<MusicCompositionRecord>().HasIndex(x => new { x.ProjectId, x.UpdatedAt });
        modelBuilder.Entity<MusicCompositionRevisionRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<MusicCompositionRevisionRecord>().HasIndex(x => new { x.CompositionId, x.RevisionNumber }).IsUnique();
        modelBuilder.Entity<MusicRenderRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<MusicRenderRecord>().HasIndex(x => new { x.CompositionRevisionId, x.CreatedAt });
        modelBuilder.Entity<SceneRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SceneRecord>().Property(x => x.Version).IsConcurrencyToken();
        modelBuilder.Entity<SceneRecord>().HasIndex(x => new { x.ProjectId, x.UpdatedAt });
        modelBuilder.Entity<SceneInstanceRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SceneInstanceRecord>().HasIndex(x => new { x.SceneId, x.SortOrder });
        modelBuilder.Entity<SceneAnnotationRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SceneAnnotationRecord>().HasIndex(x => new { x.SceneId, x.InstanceId, x.State });
        modelBuilder.Entity<SceneProposalRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SceneProposalRecord>().HasIndex(x => new { x.ProjectId, x.IdempotencyKey }).IsUnique();
        modelBuilder.Entity<SceneBlockoutPlanRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SceneBlockoutPlanRecord>().HasIndex(x => new { x.ProjectId, x.IdempotencyKey }).IsUnique();
        modelBuilder.Entity<SceneBlockoutItemRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SceneBlockoutItemRecord>().HasIndex(x => new { x.PlanId, x.SortOrder });
        modelBuilder.Entity<SceneShotBindingRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<SceneShotBindingRecord>().HasIndex(x => new { x.SceneId, x.CreatedAt });
        modelBuilder.Entity<SceneShotBindingRecord>().HasIndex(x => new { x.ShotId, x.ShotVersion }).IsUnique();
        modelBuilder.Entity<VideoGuideExportRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<VideoGuideExportRecord>().HasIndex(x => new { x.ShotId, x.CreatedAt });
        modelBuilder.Entity<VideoGuideExportRecord>().HasIndex(x => new { x.ProjectId, x.ReturnId }).IsUnique();
        modelBuilder.Entity<VideoTakeImportRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<VideoTakeImportRecord>().HasIndex(x => new { x.ExportId, x.ContentHash }).IsUnique();
        modelBuilder.Entity<ScenePerformanceRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<ScenePerformanceRecord>().Property(x => x.Revision).IsConcurrencyToken();
        // One motion source per actor: an instance has at most one performance.
        modelBuilder.Entity<ScenePerformanceRecord>().HasIndex(x => new { x.SceneId, x.InstanceId }).IsUnique();
        modelBuilder.Entity<ScenePerformanceRevisionRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<ScenePerformanceRevisionRecord>().HasIndex(x => new { x.PerformanceId, x.Revision }).IsUnique();
        modelBuilder.Entity<ScenePerformanceRevisionRecord>().HasIndex(x => new { x.ProjectId, x.IdempotencyKey }).IsUnique();
        modelBuilder.Entity<HostedVideoApprovalRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<HostedVideoApprovalRecord>().HasIndex(x => x.ManifestId);
        modelBuilder.Entity<HostedProviderFileRecord>().HasKey(x => x.Id);
        modelBuilder.Entity<HostedProviderFileRecord>().HasIndex(x => new { x.ProjectId, x.Provider, x.CredentialSlotId, x.ContentHash });
        modelBuilder.Entity<HostedVideoRunRecord>().HasKey(x => x.JobId);
        modelBuilder.Entity<HostedVideoRunRecord>().HasIndex(x => x.ShotId);
        modelBuilder.Entity<ScenePerformanceProposalRecord>().HasKey(x => x.Id);
        // Applying and rejecting race on the state: whichever lands second is refused.
        modelBuilder.Entity<ScenePerformanceProposalRecord>().Property(x => x.State).IsConcurrencyToken();
        modelBuilder.Entity<ScenePerformanceProposalRecord>().HasIndex(x => new { x.ProjectId, x.IdempotencyKey }).IsUnique();
        modelBuilder.Entity<ScenePerformanceProposalRecord>().HasIndex(x => new { x.SceneId, x.InstanceId, x.CreatedAtUnixMs });
        modelBuilder.Entity<MotionCandidateRecord>().HasKey(x => x.Id);
        // A delivery, a restart and a decision each move an attempt on from the
        // version they read, and only one of them can.
        modelBuilder.Entity<MotionCandidateRecord>().Property(x => x.Version).IsConcurrencyToken();
        modelBuilder.Entity<MotionCandidateRecord>().HasIndex(x => new { x.ProjectId, x.IdempotencyKey }).IsUnique();
        modelBuilder.Entity<MotionCandidateRecord>().HasIndex(x => new { x.SceneId, x.InstanceId, x.Number }).IsUnique();
        modelBuilder.Entity<MotionCandidateRecord>().HasIndex(x => x.State);
        modelBuilder.Entity<MotionPackageExportRecord>().HasKey(x => x.Id);
        // A delivery and a restart each move an export on from the version they read.
        modelBuilder.Entity<MotionPackageExportRecord>().Property(x => x.Version).IsConcurrencyToken();
        modelBuilder.Entity<MotionPackageExportRecord>().HasIndex(x => new { x.ProjectId, x.IdempotencyKey }).IsUnique();
        // One clip revision is one export: two exports racing for a revision cannot both have it.
        modelBuilder.Entity<MotionPackageExportRecord>().HasIndex(x => new { x.ProjectId, x.ClipId, x.Revision }).IsUnique();
        modelBuilder.Entity<MotionPackageExportRecord>().HasIndex(x => x.AttemptId);
        modelBuilder.Entity<MotionPackageExportRecord>().HasIndex(x => x.State);

        ApplyProjectScope(modelBuilder);
    }

    /// <summary>
    /// The structural safeguard for the ~250 query sites the multi-project plan
    /// measured. Scoping by hand at each site would make a single omission a
    /// silent cross-project leak; here a read cannot omit it at all.
    ///
    /// Deliberately excluded:
    /// <list type="bullet">
    /// <item>Projects — the tenant table itself; the switcher must see them all.</item>
    /// <item>LibraryAuthorities and their versions — the library is global by
    /// definition. Scoping it would defeat the entire point of a shared library.</item>
    /// <item>AssetPlacements — a pure join between an Asset and a Shot that are
    /// both already scoped, so it inherits isolation without a column.</item>
    /// <item>AuditEvents — an append-only trail that has to stay readable across
    /// projects, including for rows whose project has since been deleted.</item>
    /// </list>
    ///
    /// Raw SQL and <c>DbSet.Find</c> bypass query filters; the initializer and the
    /// backup path are the only callers that do either, and both are deliberate.
    /// </summary>
    private void ApplyProjectScope(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ShotRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<CommentRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<AssetReviewNoteRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SfxReviewRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<ShotVisualAuditRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<JobRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<ShotVersionRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SketchDocumentRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<PosePresetRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<GenerationManifestRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<AssetRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<AssetCollectionRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<ReferenceRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<ReferenceVersionRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<CandidateVersionRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<FrameMarkupRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<TimelineClipRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<VoiceProfileRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<ShotRevisionProposalRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<MusicCompositionRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<MusicCompositionRevisionRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<MusicRenderRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SceneRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SceneInstanceRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SceneAnnotationRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SceneProposalRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SceneBlockoutPlanRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SceneBlockoutItemRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<SceneShotBindingRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<VideoGuideExportRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<VideoTakeImportRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<ScenePerformanceRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<ScenePerformanceRevisionRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<HostedVideoApprovalRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<HostedProviderFileRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<HostedVideoRunRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<ScenePerformanceProposalRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<MotionCandidateRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
        modelBuilder.Entity<MotionPackageExportRecord>().HasQueryFilter(x => x.ProjectId == ActiveProjectId);
    }

    /// <summary>
    /// Stamps the active project onto new rows so an insert cannot land unscoped.
    ///
    /// The query filter makes reads safe; this makes writes safe. Without it a
    /// forgotten assignment would write ProjectId = Guid.Empty and the row would
    /// then be invisible to every project, which is a subtler failure than a leak
    /// but just as damaging to append-only evidence.
    /// </summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampNewRows();
        var changes = AssetChanges();
        var saved = base.SaveChanges(acceptAllChangesOnSuccess);
        if (changes.Count > 0) events?.Publish(changes);
        return saved;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampNewRows();
        var changes = AssetChanges();
        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (changes.Count > 0) events?.Publish(changes);
        return saved;
    }

    /// <summary>
    /// The library rows this save adds or changes, told to open pages once the
    /// save has succeeded. Read here rather than at each call site, so every
    /// way an asset arrives (upload, revision, generation, an agent) is covered.
    /// </summary>
    private List<AssetChangeEvent> AssetChanges()
    {
        if (events is null || events.SubscriberCount == 0) return [];
        return [.. ChangeTracker.Entries<AssetRecord>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => new AssetChangeEvent(
                entry.State == EntityState.Added
                    ? entry.Entity.ParentAssetId is not null || entry.Entity.RevisionNumber > 1 ? "revision-added" : "asset-added"
                    // An uploaded model becomes a revision when it is attached
                    // to a stack: the same row, newly given a parent.
                    : entry.Property(x => x.ParentAssetId) is { IsModified: true, OriginalValue: null, CurrentValue: not null }
                        ? "revision-added" : "asset-updated",
                entry.Entity.Id, entry.Entity.ProjectId, entry.Entity.Kind, entry.Entity.RevisionFamilyId, entry.Entity.RevisionNumber))];
    }

    private void StampNewRows()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State != EntityState.Added) continue;
            var property = entry.Metadata.FindProperty(nameof(ShotRecord.ProjectId));
            if (property is null || entry.Metadata.ClrType == typeof(ProjectRecord)) continue;
            if (entry.Property(property.Name).CurrentValue is Guid existing && existing != Guid.Empty) continue;
            entry.Property(property.Name).CurrentValue = ActiveProjectId;
        }
    }
}

public sealed class ProjectRecord
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Production { get; set; }
    public required string SequenceCode { get; set; }
    public required string SequenceName { get; set; }
    public int FramesPerSecond { get; set; }
    public required string AspectRatio { get; set; }
    public int DeliveryWidth { get; set; }
    public int DeliveryHeight { get; set; }
    public string ColorSpace { get; set; } = "Rec.709";
    public int AudioSampleRate { get; set; } = 48000;
    public required string VisualStyle { get; set; }
    public required string WorldCanon { get; set; }
    public required string PromptDirectives { get; set; }
    public required string NegativeDirectives { get; set; }

    /// <summary>
    /// Mirrors the in-memory active selection so it survives a restart. Exactly
    /// one project carries it; the activate endpoint clears the others in the same
    /// transaction.
    /// </summary>
    public bool IsActive { get; set; }

    /// <summary>
    /// The demo production a new workstation starts with. Set only when a fresh
    /// database seeds it; never inferred from a name or id, because an artist may
    /// have renamed that first project and made it their own.
    /// </summary>
    public bool IsSample { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ShotRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Code { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public required string Stage { get; set; }
    public required string Approval { get; set; }
    public int Version { get; set; }
    public int DurationFrames { get; set; }
    public int SortOrder { get; set; }
    public int VisualVariant { get; set; }
    public required string ContinuityState { get; set; }
    public required string Camera { get; set; }
    public required string Action { get; set; }
    public required string ReferenceIdsJson { get; set; }
    public required string ConstraintsJson { get; set; }
    public Guid? CurrentAssetId { get; set; }
    public Guid? VideoFirstFrameCandidateId { get; set; }
    public Guid? VideoLastFrameCandidateId { get; set; }
    public Guid? ProductionVideoJobId { get; set; }
    public Guid? ProductionVideoAssetId { get; set; }
    // V01: the performance the shot's video follows, pinned, and where it would
    // be made. Null until the artist saves a choice; Revision guards stale saves.
    public string? VideoChoiceMode { get; set; }
    public Guid? VideoGuideJobId { get; set; }
    public Guid? VideoGuideAssetId { get; set; }
    public string? VideoGuideContentHash { get; set; }
    public Guid? VideoGuideBindingId { get; set; }
    public int? VideoGuideFromFrame { get; set; }
    public int? VideoGuideToFrame { get; set; }
    public string? VideoDestinationId { get; set; }
    public int VideoChoiceRevision { get; set; }
    public DateTimeOffset? VideoChoiceSavedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class CommentRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public int Version { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public required string Body { get; set; }
    public required string State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ReferenceId { get; set; }
    public int? ReferenceVersion { get; set; }
}

/// <summary>
/// A person's decision about one sound from a MOSS list: accepted (naming the
/// take), rejected with an optional note, or pending. The takes themselves are
/// files MOSS wrote; only the decision lives here.
/// </summary>
public sealed class SfxReviewRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string SoundName { get; set; }
    public required string Decision { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset? DecidedAt { get; set; }
    public string? AcceptedTakeSha256 { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AssetReviewNoteRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid AssetId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public required string Body { get; set; }
    public required string State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// What the note is attached to: <c>Point</c> (x/y on an image),
    /// <c>Time</c> (a moment in video or audio), <c>View</c> (a model's orbit
    /// camera) or <c>None</c> (the asset as a whole). Notes written before
    /// other kinds could be noted were all image pins, which is the default.
    /// </summary>
    public string Anchor { get; set; } = "Point";
    public double? TimeSeconds { get; set; }
    public double? ViewYaw { get; set; }
    public double? ViewPitch { get; set; }

    /// <summary>
    /// What a note about a character also keeps, as JSON: the part, the pose or
    /// motion and the moment it was seen in, and joints an assistant suggested.
    /// </summary>
    public string? Context { get; set; }
}

public sealed class ShotRevisionProposalRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public int BaseVersion { get; set; }
    public DateTimeOffset BaseUpdatedAt { get; set; }
    public required string CreativeDirection { get; set; }
    public required string Rationale { get; set; }
    public required string DesiredMediaType { get; set; }
    public required string AuthorityIdsJson { get; set; }
    public required string NoteIdsJson { get; set; }
    public required string State { get; set; }
    public required string IdempotencyKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long CreatedAtUnixMs { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    /// <summary>When the artist pushed this accepted direction into the revision surface. Applying twice replays this one.</summary>
    public DateTimeOffset? AppliedAt { get; set; }
    /// <summary>The director-context token the agent had read when it proposed. A view that moved on invalidates the proposal.</summary>
    public string? ObservedStateToken { get; set; }
    /// <summary>Constraints the proposal promises not to touch. Always a subset of the shot's own rules and locked authorities.</summary>
    public string PreservedConstraintsJson { get; set; } = "[]";
}

public sealed class ShotVisualAuditRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public int ShotVersion { get; set; }
    public Guid AssetId { get; set; }
    public required string AssetHash { get; set; }
    public required string ContractHash { get; set; }
    public required string State { get; set; }
    public required string GateState { get; set; }
    public required string Summary { get; set; }
    public required string FindingsJson { get; set; }
    public required string DecisionsJson { get; set; }
    public string? AdoptedShotProposalJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class JobRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public required string ShotCode { get; set; }
    public required string Kind { get; set; }
    public required string State { get; set; }
    public int Progress { get; set; }
    public required string Phase { get; set; }
    public required string Backend { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    /// <summary>
    /// When the artist acknowledged a terminal failure. A dismissal that lived
    /// only in the page came back on every reload, so a job that failed once
    /// went on interrupting for ever. Seen is a fact about the job, not about
    /// the tab it was seen in.
    /// </summary>
    public DateTimeOffset? AcknowledgedAt { get; set; }
    /// <summary>
    /// Something about a job that is still running and needs the artist's
    /// attention, such as a ComfyUI render that has stopped making progress.
    /// Cleared when progress resumes or the job ends; never an error by itself.
    /// </summary>
    public string? Warning { get; set; }
    public string? Error { get; set; }
    public Guid? ManifestId { get; set; }
    public string? AdapterId { get; set; }
    public Guid? OutputAssetId { get; set; }
    public string? ProviderRequestId { get; set; }
    public int Attempt { get; set; } = 1;
    public Guid? RetryOfJobId { get; set; }
    public DateTimeOffset? LastHeartbeatAt { get; set; }
    public string WorkType { get; set; } = "Shot";
    public string? RequestJson { get; set; }
    public string? ResultJson { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? LeaseOwner { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public int DeliveryCount { get; set; }
}

public sealed class ShotVersionRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public int Version { get; set; }
    public required string Code { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public required string Stage { get; set; }
    public required string Approval { get; set; }
    public int DurationFrames { get; set; }
    public int VisualVariant { get; set; }
    public required string Camera { get; set; }
    public required string Action { get; set; }
    public required string ReferenceIdsJson { get; set; }
    public required string ConstraintsJson { get; set; }
    public required string ManifestHash { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? VideoFirstFrameCandidateId { get; set; }
    public Guid? VideoLastFrameCandidateId { get; set; }
    public Guid? ProductionVideoJobId { get; set; }
    public Guid? ProductionVideoAssetId { get; set; }
    public DateTimeOffset RatifiedAt { get; set; }
}

public sealed class AuditEventRecord
{
    public Guid Id { get; set; }
    public required string Type { get; set; }
    public required string TargetType { get; set; }
    public required string TargetId { get; set; }
    public required string PayloadJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class SketchDocumentRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public int Revision { get; set; }
    public required string CreativeBrief { get; set; }
    public required string ContentJson { get; set; }
    public Guid? UnderlayAssetId { get; set; }
    public Guid? CompositionAssetId { get; set; }
    public required string ContentHash { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class PosePresetRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public required string JointsJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class FrameMarkupRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public int Version { get; set; }
    public int Revision { get; set; }
    public required string StrokesJson { get; set; }
    public required string ContentHash { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class TimelineClipRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Track { get; set; }
    public required string Label { get; set; }
    public int StartFrame { get; set; }
    public int DurationFrames { get; set; }
    public double TrimStartSeconds { get; set; }
    public double Volume { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? VoiceProfileId { get; set; }
    public required string Text { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class VoiceProfileRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public required string Kind { get; set; }
    public required string Provider { get; set; }
    public required string ProviderVoiceId { get; set; }
    public required string CharacterName { get; set; }
    public string? CharacterReferenceId { get; set; }
    public Guid? SampleAssetId { get; set; }
    public required string ConsentAttestation { get; set; }
    public DateTimeOffset? ConsentedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class GenerationManifestRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public required string ShotCode { get; set; }
    public int ShotVersion { get; set; }
    public Guid SketchId { get; set; }
    public int SketchRevision { get; set; }
    public required string Route { get; set; }
    public required string Purpose { get; set; }
    public required string State { get; set; }
    public required string CreativeBrief { get; set; }
    public required string AuthoritiesJson { get; set; }
    public required string ConstraintsJson { get; set; }
    public required string ManifestJson { get; set; }
    public required string ManifestHash { get; set; }
    public bool ProviderCallMade { get; set; }
    public Guid? CompositionAssetId { get; set; }
    public string? CompositionAssetHash { get; set; }
    public Guid? LastFrameAssetId { get; set; }
    public string? LastFrameAssetHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AssetRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Kind { get; set; }
    public required string OriginalFileName { get; set; }
    public required string MimeType { get; set; }
    public long Bytes { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public double? DurationSeconds { get; set; }
    public required string ContentHash { get; set; }
    public required string StoragePath { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string DisplayName { get; set; } = "";
    public Guid? CollectionId { get; set; }
    public string TagsJson { get; set; } = "[]";
    public string Notes { get; set; } = "";
    public string Source { get; set; } = "Imported";
    public bool IsArchived { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? RevisionFamilyId { get; set; }
    public int? RevisionNumber { get; set; }
    public bool IsCurrentRevision { get; set; }
    public Guid? ParentAssetId { get; set; }
    public string RevisionPrompt { get; set; } = "";
    public string RevisionEngine { get; set; } = "";

    /// <summary>
    /// When a person accepted this asset, and who said so.
    ///
    /// Acceptance lives on the asset that was accepted, and that is the whole
    /// mechanism: a prepared derivative is a new revision and therefore a new
    /// row, so it starts unaccepted however long its parent has been approved.
    /// Nothing has to remember to clear anything.
    /// </summary>
    public DateTimeOffset? PreparationAcceptedAt { get; set; }
    public string PreparationAcceptedBy { get; set; } = "";
    public string PreparationAcceptanceNote { get; set; } = "";

    /// <summary>
    /// Set when a derivative's triangle or vertex count differs from the
    /// revision it was prepared from. A rig or an anchor agreed against the
    /// old surface cannot follow it across that, so it is recorded on the
    /// asset rather than left for a reader to derive from two profiles.
    /// </summary>
    public bool PreparationTopologyChanged { get; set; }

    /// <summary>
    /// Whether a person has said this revision is fit to ship: Pending until
    /// somebody looks, then Approved or ChangesRequested with a short reason.
    ///
    /// Per revision, for the same reason acceptance is: a new revision is a new
    /// row, so it starts Pending however its parent was judged, and nothing has
    /// to remember to clear anything.
    /// </summary>
    public string ReviewDecision { get; set; } = "Pending";
    public string ReviewNote { get; set; } = "";
    public DateTimeOffset? ReviewDecidedAt { get; set; }

    /// <summary>
    /// The revision whose send-back this one answers, and what was asked,
    /// copied so the request stays readable whatever later happens to it.
    /// </summary>
    public Guid? ReviewAnswersAssetId { get; set; }
    public string ReviewAnswersNote { get; set; } = "";
    /// <summary>The image this asset was made from, such as a model's concept art. Shown beside it and linked back.</summary>
    public Guid? ReferenceAssetId { get; set; }
}

public sealed class AssetCollectionRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public required string Color { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AssetPlacementRecord
{
    public Guid Id { get; set; }
    public Guid AssetId { get; set; }
    public Guid ShotId { get; set; }
    public required string Role { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// A reusable authority that belongs to no project.
///
/// The library is a separate table rather than a flag on <see cref="ReferenceRecord"/>
/// because every entity table is project-scoped by a query filter: a "global row" in
/// a filtered table would be invisible to every project. Identity is a Guid here,
/// not a slug, because the library is one global namespace while reference slugs are
/// deliberately per-project.
/// </summary>
public sealed class LibraryAuthorityRecord
{
    public Guid Id { get; set; }
    /// <summary>Readable id carried into a project on import, when it is free there.</summary>
    public required string Slug { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public int CurrentVersion { get; set; }
    public int LastIssuedVersion { get; set; }
    public required string Accent { get; set; }
    public int VisualVariant { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// One immutable version of a library authority.
///
/// The image is stored as a self-sufficient descriptor rather than a foreign key to
/// <see cref="AssetRecord"/>. Asset rows are project-scoped, so a key would point at
/// a row invisible to any other project — and would dangle entirely once the
/// originating project was deleted, since deletion removes asset rows while
/// deliberately keeping the content-addressed files. A descriptor lets any project
/// materialise its own row over the same bytes.
/// </summary>
public sealed class LibraryAuthorityVersionRecord
{
    public Guid Id { get; set; }
    public Guid LibraryAuthorityId { get; set; }
    public int Version { get; set; }
    public required string Description { get; set; }
    public required string LockedConstraint { get; set; }
    public required string ContentHash { get; set; }
    public DateTimeOffset RatifiedAt { get; set; }
    /// <summary>Which project this version was promoted from, for the trail.</summary>
    public Guid? OriginProjectId { get; set; }
    public string? ImageContentHash { get; set; }
    public string? ImageStoragePath { get; set; }
    public string? ImageMimeType { get; set; }
    public long? ImageBytes { get; set; }
    public int? ImageWidth { get; set; }
    public int? ImageHeight { get; set; }
}

public sealed class ReferenceRecord
{
    public required string Id { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>
    /// Provenance for an imported authority: which library authority it came from
    /// and the exact version taken. Never a live link — the row is a copy, so
    /// editing the library cannot alter a frame already delivered here. Comparing
    /// OriginVersion to the library head is what surfaces "library is at v7, you
    /// have v4".
    /// </summary>
    public Guid? OriginLibraryId { get; set; }
    public int? OriginVersion { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public int CurrentVersion { get; set; }
    public int LastIssuedVersion { get; set; }
    public required string Status { get; set; }
    public required string Accent { get; set; }
    public int VisualVariant { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ReferenceVersionRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string ReferenceId { get; set; }
    public int Version { get; set; }
    public required string Description { get; set; }
    public required string LockedConstraint { get; set; }
    public Guid? ImageAssetId { get; set; }
    public required string ContentHash { get; set; }
    public DateTimeOffset RatifiedAt { get; set; }
}

public sealed class CandidateVersionRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public int Version { get; set; }
    public required string Stage { get; set; }
    public required string Approval { get; set; }
    public bool IsCurrent { get; set; }
    public Guid? AssetId { get; set; }
    public Guid? SourceManifestId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
}

/// <summary>
/// The editable working state of one small scene: where the inspection camera
/// sits, how it is lit, and a monotonic version so a save built on a stale read
/// is refused instead of erasing newer work.
/// </summary>
public sealed class SceneRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public int Version { get; set; }
    public double CameraYaw { get; set; }
    public double CameraPitch { get; set; }
    public double CameraDistance { get; set; }
    public double CameraTargetX { get; set; }
    public double CameraTargetY { get; set; }
    public double CameraTargetZ { get; set; }
    public double CameraFieldOfView { get; set; }
    public double KeyLightIntensity { get; set; }
    public double KeyLightYaw { get; set; }
    public double KeyLightPitch { get; set; }
    public double AmbientLightIntensity { get; set; }
    public string? EnvironmentJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// One placed object. Two instances may reference the same model revision and
/// still be moved independently, which is why the transform lives here and not
/// on the asset.
/// </summary>
public sealed class SceneInstanceRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SceneId { get; set; }
    /// <summary>The exact model revision this instance is pinned to, or null while it is a placeholder.</summary>
    public Guid? AssetId { get; set; }
    /// <summary>Simple geometry drawn in place of a model. Null once a model is pinned.</summary>
    public string? PlaceholderShape { get; set; }
    public double PlaceholderSizeX { get; set; }
    public double PlaceholderSizeY { get; set; }
    public double PlaceholderSizeZ { get; set; }
    /// <summary>A Person stand-in's pose preset. Null for every other shape.</summary>
    public string? PlaceholderPose { get; set; }
    /// <summary>The library image a Card stand-in shows. Null for every other shape.</summary>
    public Guid? PlaceholderImageAssetId { get; set; }
    /// <summary>A cast Person's identity mode, "Exact character" or "Anonymous". Null for an uncast person and every other shape.</summary>
    public string? PlaceholderIdentityMode { get; set; }
    /// <summary>The character authority an exact-character Person carries. Null otherwise.</summary>
    public string? PlaceholderCharacterReferenceId { get; set; }
    /// <summary>The appearance or role authority a Person wears. Null when the shot's direction decides.</summary>
    public string? PlaceholderWardrobeReferenceId { get; set; }
    /// <summary>"Replace" when a Card stands in for a subject. Null for the default background plate and every other shape.</summary>
    public string? PlaceholderCardRole { get; set; }
    /// <summary>
    /// A Person's custom pose as JSON: an XYZ turn in radians for every joint, in
    /// <see cref="Services.PersonPose.Joints"/> order. Null for a preset pose,
    /// which <see cref="PlaceholderPose"/> names on its own.
    /// </summary>
    public string? PlaceholderJointsJson { get; set; }
    /// <summary>What this object is for, when a blockout plan put it here.</summary>
    public string? Role { get; set; }
    /// <summary>The construction plan this object came from, so its reasoning stays inspectable.</summary>
    public Guid? SourcePlanId { get; set; }
    /// <summary>The clip bound to this one object, with its own playback settings.</summary>
    public Guid? ClipAssetId { get; set; }
    public string? ClipName { get; set; }
    public double ClipStart { get; set; }
    public double ClipEnd { get; set; }
    public double ClipSpeed { get; set; } = 1;
    public double ClipTime { get; set; }
    public bool ClipLoop { get; set; }
    /// <summary>How this object's clip moves its root: Hold or Offset, never both.</summary>
    public string? ClipRootMotion { get; set; }
    /// <summary>
    /// The scene-motion rules this clip binding plays under. A row written
    /// before the column existed, and a project package exported before it, is
    /// version 1 and keeps playing as it was drawn; see SceneMotion.
    /// </summary>
    public int ClipMotionVersion { get; set; } = 1;
    /// <summary>A rigid part's declared pivot and swing, for an object with no skeleton.</summary>
    public string? MotionAxis { get; set; }
    public double MotionPivotX { get; set; }
    public double MotionPivotY { get; set; }
    public double MotionPivotZ { get; set; }
    public double MotionFrom { get; set; }
    public double MotionTo { get; set; }
    public double MotionSeconds { get; set; }
    public bool MotionPingPong { get; set; }
    /// <summary>
    /// The rules this swing plays under. A row written before the column
    /// existed, and a project package exported before it, is version 1 until
    /// its hinge is carried over; see RigidMotionSampler.
    /// </summary>
    public int MotionVersion { get; set; } = 1;
    public required string Name { get; set; }
    public int SortOrder { get; set; }
    public double PositionX { get; set; }
    public double PositionY { get; set; }
    public double PositionZ { get; set; }
    public double RotationX { get; set; }
    public double RotationY { get; set; }
    public double RotationZ { get; set; }
    public double ScaleX { get; set; }
    public double ScaleY { get; set; }
    public double ScaleZ { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// P02 · the performance one actor (scene instance) has. It points at its head
/// revision; <see cref="Revision"/> is that revision's number and the
/// concurrency token, so a save built on an older revision is refused.
/// </summary>
public sealed class ScenePerformanceRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SceneId { get; set; }
    public Guid InstanceId { get; set; }
    public int Revision { get; set; }
    public Guid HeadRevisionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// One immutable revision of a performance. Nothing updates a row once it is
/// written: an undo is a new revision that restores older content.
/// </summary>
public sealed class ScenePerformanceRevisionRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid PerformanceId { get; set; }
    public int Revision { get; set; }
    /// <summary>The revision an undo of this one restores; null for the first.</summary>
    public int? ParentRevision { get; set; }
    /// <summary>For an undo, the revision whose content it restored.</summary>
    public int? RestoresRevision { get; set; }
    /// <summary>Save or Undo.</summary>
    public required string Kind { get; set; }
    /// <summary>Who asked for it: Manual for the ordinary controls.</summary>
    public required string Origin { get; set; }
    /// <summary>The validated <c>framewright.performance/1</c> payload, with this project's ids.</summary>
    public required string PayloadJson { get; set; }
    public required string PayloadHash { get; set; }
    /// <summary>The hash the payload had in the project it was imported from, kept as provenance.</summary>
    public string? SourcePayloadHash { get; set; }
    public required string ChangesJson { get; set; }
    public int SceneVersion { get; set; }
    /// <summary>The model revision the actor was pinned to when this was saved.</summary>
    public Guid? ActorAssetId { get; set; }
    public required string IdempotencyKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// P05 · a staged change to one actor's performance over one frame range. It
/// keeps the base it was made on (scene version, revision, payload and its
/// hash, the state token) beside the proposed payload, so its diff can be read
/// again and a base that has moved on makes it stale rather than applied over
/// newer work. Only <see cref="State"/>, the decision and the applied revision
/// ever change; the payloads never do.
/// </summary>
public sealed class ScenePerformanceProposalRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SceneId { get; set; }
    public Guid InstanceId { get; set; }
    public int BaseSceneVersion { get; set; }
    /// <summary>The performance revision it was made on; 0 when the actor had only its clip binding.</summary>
    public int BaseRevision { get; set; }
    public required string BasePayloadHash { get; set; }
    public required string BasePayloadJson { get; set; }
    public int RangeStart { get; set; }
    public int RangeEnd { get; set; }
    /// <summary>The scene time the proposer was looking at, when it said.</summary>
    public double? ObservedTime { get; set; }
    /// <summary>The scene camera when it was staged, read by the service rather than told.</summary>
    public string? CameraJson { get; set; }
    /// <summary>manual, mcp or webmcp.</summary>
    public required string Origin { get; set; }
    /// <summary>Why, in the proposer's words. Untrusted text, shown and never followed.</summary>
    public required string Rationale { get; set; }
    public required string PayloadJson { get; set; }
    public required string PayloadHash { get; set; }
    /// <summary>The hash the proposed payload had in the project it was imported from, kept as provenance.</summary>
    public string? SourcePayloadHash { get; set; }
    /// <summary>Pending, Applied, Rejected or Stale.</summary>
    public required string State { get; set; }
    public string? StaleReason { get; set; }
    public int? AppliedRevision { get; set; }
    public required string IdempotencyKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long CreatedAtUnixMs { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
}

/// <summary>
/// P04 · one owned compiler attempt at a motion candidate for one actor's
/// held contact. Its identity (the two request ids) and its state are written
/// before the compiler is started, so a restart reconciles this attempt and
/// never starts another. The frozen requests, receipts and result stay here,
/// on the server; the browser is told identifiers and numbers only.
/// </summary>
/// <summary>
/// G02 · one export of an approved motion candidate as a game-engine motion
/// package. Its identity, inputs and frozen request are written before the
/// compiler starts, so a restart reconciles this export and never starts
/// another. The package folder, request and receipt stay on this machine; the
/// browser is told package-relative paths, hashes and words.
/// </summary>
public sealed class MotionPackageExportRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    /// <summary>The approved motion candidate this package carries.</summary>
    public Guid AttemptId { get; set; }
    public Guid SceneId { get; set; }
    public Guid InstanceId { get; set; }
    public int AttemptNumber { get; set; }
    /// <summary>Queued, Running, Completed, Refused, Failed or Interrupted.</summary>
    public required string State { get; set; }
    public required string Progress { get; set; }
    /// <summary>Bumped on every change; the concurrency token.</summary>
    public int Version { get; set; }
    public required string RequestId { get; set; }
    public required string IdempotencyKey { get; set; }
    /// <summary>The hash of what was asked, so a repeated key with another body is refused.</summary>
    public required string RequestHash { get; set; }
    /// <summary>The hash of every input the package is made from; the same inputs are the same package.</summary>
    public required string InputsHash { get; set; }
    public required string PackageId { get; set; }
    public required string ClipId { get; set; }
    public required string ClipName { get; set; }
    /// <summary>The clip's revision: one more than any earlier export of the same clip id in this project.</summary>
    public int Revision { get; set; }
    public required string SkeletonProfile { get; set; }
    public required string LicenseId { get; set; }
    public required string WeightCurve { get; set; }
    /// <summary>The events as the package carries them: name, kind and exact time.</summary>
    public required string EventsJson { get; set; }
    /// <summary>The approved clip's content hash and the attempt receipt's hash, as they were when this export was asked for.</summary>
    public required string ClipContentHash { get; set; }
    public required string AttemptReceiptSha256 { get; set; }
    /// <summary>The compiler request as frozen, with its local paths. Never sent to a browser.</summary>
    public required string RequestJson { get; set; }
    public string? ReceiptJson { get; set; }
    public string? ReceiptSha256 { get; set; }
    public string? ManifestSha256 { get; set; }
    /// <summary>Every file of the verified package, package-relative, with its hash and size.</summary>
    public string? FilesJson { get; set; }
    public long Bytes { get; set; }
    public string? Refusal { get; set; }
    public string? Failure { get; set; }
    /// <summary>True when a restart found this export's finished package and adopted it.</summary>
    public bool Adopted { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class MotionCandidateRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SceneId { get; set; }
    public Guid InstanceId { get; set; }
    /// <summary>1, 2, 3 for this actor, in the order the artist asked.</summary>
    public int Number { get; set; }
    /// <summary>The rejected or refused attempt this one corrects.</summary>
    public Guid? CorrectionOfId { get; set; }
    public required string ContactId { get; set; }
    /// <summary>Queued, Running, Completed, Refused, Failed or Interrupted.</summary>
    public required string State { get; set; }
    /// <summary>What it is doing now, in words.</summary>
    public required string Progress { get; set; }
    /// <summary>Bumped on every change; the concurrency token.</summary>
    public int Version { get; set; }
    public required string RecipeRequestId { get; set; }
    public required string InteractionRequestId { get; set; }
    public required string IdempotencyKey { get; set; }
    /// <summary>The hash of what was asked, so a repeated key with another body is refused.</summary>
    public required string RequestHash { get; set; }
    public int SceneVersion { get; set; }
    public int PerformanceRevision { get; set; }
    /// <summary>The hash of the scene-derived inputs, recomputed to flag a stale result.</summary>
    public required string InputsHash { get; set; }
    public required string LibraryId { get; set; }
    public required string LibraryName { get; set; }
    public required string LibrarySha256 { get; set; }
    /// <summary>The checked plan and its transitions.</summary>
    public required string PlanJson { get; set; }
    /// <summary>The frozen inputs and events as the artist sees them.</summary>
    public required string InputsJson { get; set; }
    /// <summary>Both compiler requests as frozen, with their local paths. Never sent to a browser.</summary>
    public required string FrozenJson { get; set; }
    public string? RecipeReceiptJson { get; set; }
    public string? ReceiptJson { get; set; }
    public string? ReceiptSha256 { get; set; }
    /// <summary>The validated comparison: baseline and candidate contact, events, bones and model.</summary>
    public string? ResultJson { get; set; }
    public string? Refusal { get; set; }
    public string? Failure { get; set; }
    public Guid? ClipAssetId { get; set; }
    public string? ClipName { get; set; }
    public string? ClipContentHash { get; set; }
    /// <summary>True when a restart found this attempt's finished output and adopted it.</summary>
    public bool Adopted { get; set; }
    /// <summary>Pending, Approved or Rejected. Approved and Rejected are final.</summary>
    public required string Decision { get; set; }
    public string? DecisionNote { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public int? UsedInRevision { get; set; }
    public string? UseIdempotencyKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>
/// A note left on one object in a scene.
///
/// The anchor is a point in the instance's own local space, recorded together
/// with the model revision it was placed against. If that instance is later
/// pinned to a different revision the geometry underneath has changed, so the
/// note is reported stale rather than being silently moved to a point that
/// means something else now.
/// </summary>
public sealed class SceneAnnotationRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SceneId { get; set; }
    public Guid InstanceId { get; set; }
    /// <summary>The exact model revision the anchor was measured against.</summary>
    public Guid AssetId { get; set; }
    public double AnchorX { get; set; }
    public double AnchorY { get; set; }
    public double AnchorZ { get; set; }
    /// <summary>The view the artist was looking from when the note was placed.</summary>
    public double CameraYaw { get; set; }
    public double CameraPitch { get; set; }
    public double CameraDistance { get; set; }
    public double CameraTargetX { get; set; }
    public double CameraTargetY { get; set; }
    public double CameraTargetZ { get; set; }
    public required string Body { get; set; }
    public required string State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// A staged change to exactly one scene instance. It records the scene version
/// and director-context token it was built on, so a proposal made against a
/// view that has since moved is refused rather than applied to different work.
/// </summary>
public sealed class SceneProposalRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SceneId { get; set; }
    public Guid InstanceId { get; set; }
    public int BaseSceneVersion { get; set; }
    public required string ObservedStateToken { get; set; }
    public required string Direction { get; set; }
    public required string Rationale { get; set; }
    /// <summary>Null means "leave this alone"; only named axes are proposed.</summary>
    public string? PositionJson { get; set; }
    public string? RotationJson { get; set; }
    public string? ScaleJson { get; set; }
    public required string State { get; set; }
    public required string IdempotencyKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long CreatedAtUnixMs { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
}

/// <summary>
/// A construction plan read off one reference image: what objects the scene
/// needs, which of them the library already has, what stands in for the rest,
/// and what the plan is unsure about. It creates nothing until the artist
/// approves it, and approving it never dispatches a provider.
/// </summary>
public sealed class SceneBlockoutPlanRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ReferenceAssetId { get; set; }
    /// <summary>The exact reference bytes the plan was read from.</summary>
    public required string ReferenceContentHash { get; set; }
    public required string Title { get; set; }
    public required string Summary { get; set; }
    public required string State { get; set; }
    public double CameraYaw { get; set; }
    public double CameraPitch { get; set; }
    public double CameraDistance { get; set; }
    public double CameraTargetX { get; set; }
    public double CameraTargetY { get; set; }
    public double CameraTargetZ { get; set; }
    public double CameraFieldOfView { get; set; }
    /// <summary>What the plan took for granted, kept verbatim so it can be argued with.</summary>
    public required string AssumptionsJson { get; set; }
    /// <summary>What the reference did not show: occlusions, guesses, and unreadable areas.</summary>
    public required string UncertaintiesJson { get; set; }
    public required string IdempotencyKey { get; set; }
    /// <summary>The scene this plan built, once the artist approved it.</summary>
    public Guid? SceneId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long CreatedAtUnixMs { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
}

/// <summary>
/// One object in a construction plan. It either matches a model the project
/// already holds or describes simple geometry to stand in for one, never both,
/// and it records which scene object it became.
/// </summary>
public sealed class SceneBlockoutItemRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid PlanId { get; set; }
    public int SortOrder { get; set; }
    public required string Role { get; set; }
    public Guid? MatchAssetId { get; set; }
    public string? PlaceholderShape { get; set; }
    public double PlaceholderSizeX { get; set; }
    public double PlaceholderSizeY { get; set; }
    public double PlaceholderSizeZ { get; set; }
    /// <summary>A planned Person's pose; empty for every other shape.</summary>
    public string? PlaceholderPose { get; set; }
    /// <summary>The project image a planned Card shows; empty for every other shape.</summary>
    public Guid? PlaceholderImageAssetId { get; set; }
    /// <summary>A planned Person's identity mode, stored as a scene's cast is: null for an uncast person and every other shape.</summary>
    public string? PlaceholderIdentityMode { get; set; }
    /// <summary>The character authority a planned exact-character Person carries. Null otherwise.</summary>
    public string? PlaceholderCharacterReferenceId { get; set; }
    /// <summary>The appearance or role authority a planned Person wears. Null when the shot's direction decides.</summary>
    public string? PlaceholderWardrobeReferenceId { get; set; }
    public double PositionX { get; set; }
    public double PositionY { get; set; }
    public double PositionZ { get; set; }
    public double RotationX { get; set; }
    public double RotationY { get; set; }
    public double RotationZ { get; set; }
    public double ScaleX { get; set; }
    public double ScaleY { get; set; }
    public double ScaleZ { get; set; }
    public required string MotionIntent { get; set; }
    public required string Confidence { get; set; }
    public required string Note { get; set; }
    /// <summary>The scene object this item became, once the plan was applied.</summary>
    public Guid? InstanceId { get; set; }
}

/// <summary>
/// One immutable scene-to-shot snapshot. The editable scene may continue to
/// change; this row and its rendered still continue to describe the exact
/// source that entered candidate review.
/// </summary>
public sealed class SceneShotBindingRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid SceneId { get; set; }
    public required string SceneName { get; set; }
    public int SceneVersion { get; set; }
    public Guid ShotId { get; set; }
    public required string ShotCode { get; set; }
    public int ShotVersion { get; set; }
    public required string CameraJson { get; set; }
    public double StartTime { get; set; }
    public double EndTime { get; set; }
    public double StillTime { get; set; }
    public int DeliveryWidth { get; set; }
    public int DeliveryHeight { get; set; }
    public int FramesPerSecond { get; set; }
    public required string ColorSpace { get; set; }
    public required string SnapshotJson { get; set; }
    public required string SnapshotHash { get; set; }
    public Guid StillAssetId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class MusicCompositionRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public Guid CurrentRevisionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class MusicCompositionRevisionRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid CompositionId { get; set; }
    public int RevisionNumber { get; set; }
    public Guid? ParentRevisionId { get; set; }
    public required string EditSummary { get; set; }
    public required string CompositionJson { get; set; }
    public required string AbcNotation { get; set; }
    public required string ContentHash { get; set; }
    public required string PlanArtifactManifestJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class MusicRenderRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid CompositionRevisionId { get; set; }
    public Guid JobId { get; set; }
    public Guid AssetId { get; set; }
    public required string Renderer { get; set; }
    public required string SettingsJson { get; set; }
    public required string ArtifactManifestJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// V01a · a guide exported for a tool Framewright has no connection to. Its id
/// is the return ID an imported take must name. The folder is rebuilt from
/// these frozen facts and the content store, so it is the same bytes every time.
/// </summary>
public sealed class VideoGuideExportRecord
{
    public Guid Id { get; set; }
    /// <summary>The ID printed in the folder. It survives a project copy, which gives the row a new <see cref="Id"/>.</summary>
    public Guid ReturnId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public required string ShotCode { get; set; }
    public int ShotVersion { get; set; }
    public Guid GuideJobId { get; set; }
    public Guid GuideAssetId { get; set; }
    public required string GuideContentHash { get; set; }
    public Guid GuideBindingId { get; set; }
    public int FramesPerSecond { get; set; }
    public int FrameCount { get; set; }
    public required string Destination { get; set; }
    public required string Direction { get; set; }
    /// <summary>The ordered files: path, role, asset, hash and size.</summary>
    public required string FilesJson { get; set; }
    public required string ManifestJson { get; set; }
    public required string ManifestHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// V01a · a take made outside Framewright and returned against an export. Its
/// tool and settings are what the artist typed, never verified; its picture
/// facts are what the probe read. An import is never current or approved by itself.
/// </summary>
public sealed class VideoTakeImportRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public Guid ExportId { get; set; }
    public Guid AssetId { get; set; }
    public required string ContentHash { get; set; }
    public int Attempt { get; set; }
    public required string Tool { get; set; }
    public required string Settings { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double FramesPerSecond { get; set; }
    public long FrameCount { get; set; }
    public double DurationSeconds { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// V01b · the artist's approval to upload one frozen hosted packet and start
/// its job: bound to the manifest hash and to the consent view they saw. It is
/// consumed by exactly one job; a new attempt needs a new approval.
/// </summary>
public sealed class HostedVideoApprovalRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public Guid ManifestId { get; set; }
    public string ManifestHash { get; set; } = "";
    public string AdapterId { get; set; } = "";
    public string ConsentDigest { get; set; } = "";
    public string FilesJson { get; set; } = "[]";
    public int EstimatedUsdCents { get; set; }
    public Guid? JobId { get; set; }
    public DateTimeOffset ApprovedAt { get; set; }
}

/// <summary>
/// V01b · a file Framewright uploaded to a hosted provider: its remote id,
/// bound to this project, this provider and the credential slot that uploaded
/// it, so it is never reused for another project or account.
/// </summary>
public sealed class HostedProviderFileRecord
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ManifestId { get; set; }
    public Guid JobId { get; set; }
    public string Provider { get; set; } = "";
    public string CredentialSlotId { get; set; } = "";
    public string Role { get; set; } = "";
    public Guid AssetId { get; set; }
    public string ContentHash { get; set; } = "";
    public string RemoteFileId { get; set; } = "";
    public DateTimeOffset UploadedAt { get; set; }
}

/// <summary>
/// V01b · what one hosted job has done at the provider: when submission began,
/// the remote id and status as the provider gave them, actual usage kept apart
/// from the estimate, and the archived original beside the editing copy.
/// </summary>
public sealed class HostedVideoRunRecord
{
    public Guid JobId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ShotId { get; set; }
    public Guid ManifestId { get; set; }
    public string Provider { get; set; } = "";
    public DateTimeOffset? SubmissionStartedAt { get; set; }
    public string? RemoteVideoId { get; set; }
    public string? RemoteStatus { get; set; }
    public string? ActualUsageJson { get; set; }
    public Guid? OriginalAssetId { get; set; }
    public Guid? EditingAssetId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
