import type { JointTurns } from './scenePoses.ts'

export type Workspace = 'board' | 'assets' | 'world' | 'authority' | 'scene' | 'shot' | 'review' | 'sequence' | 'sounds' | 'animate'
export type ShotStage = 'Sketch' | 'Draft' | 'Final' | 'Video'
export type ApprovalState = 'Working' | 'NeedsWork' | 'Ratified'
export type GenerationRoute = 'FastDraft' | 'PrecisionDraft'
export type GenerationPurpose = 'Draft' | 'Final' | 'Video' | 'Cutout' | 'NewAngle'
export type VideoQuality = 'Low' | 'Medium' | 'High' | 'Max'

export interface ProjectSummary { id: string; name: string; production: string; sequenceCode: string; sequenceName: string; framesPerSecond: number; aspectRatio: string; deliveryWidth: number; deliveryHeight: number; visualStyle: string; worldCanon: string; promptDirectives: string; negativeDirectives: string; updatedAt: string; colorSpace: 'Rec.709' | 'Display P3 D65' | 'Rec.2020'; audioSampleRate: 44100 | 48000 | 96000; isSample?: boolean }
/** One row in the project switcher. Counts come from the server, which reads them across the scope. */
export interface ProjectListItem { id: string; name: string; production: string; sequenceCode: string; sequenceName: string; shotCount: number; authorityCount: number; isActive: boolean; updatedAt: string; isSample?: boolean }
export interface ProjectDeletionSummary { name: string; shots: number; authorities: number; ratifiedVersions: number; assetRecords: number }
export interface PortableProjectImportSummary { projectId: string; name: string; shotCount: number; assetCount: number; sceneCount: number; sceneShotBindingCount: number; idsRemapped: boolean; detail: string }
export interface ProposedAuthority { name: string; category: string; description: string; lockedConstraint: string; accent: string }
/** A Codex proposal for a new project. Never applied automatically — it fills the editable form. */
export interface ProjectInterviewProposal { name: string; production: string; sequenceCode: string; sequenceName: string; framesPerSecond: number; aspectRatio: string; deliveryWidth: number; deliveryHeight: number; visualStyle: string; worldCanon: string; promptDirectives: string; negativeDirectives: string; starterAuthorities: ProposedAuthority[]; rationale: string; live: boolean; detail: string }
export interface ShotSummary { id: string; code: string; title: string; description: string; stage: ShotStage; approval: ApprovalState; version: number; durationFrames: number; sortOrder: number; visualVariant: number; openComments: number; continuityState: string; camera: string; action: string; referenceIds: string[]; constraints: string[]; updatedAt: string; currentAssetId?: string; currentAssetUrl?: string; videoFirstFrameCandidateId?: string; videoLastFrameCandidateId?: string; productionVideoJobId?: string; productionVideoAssetId?: string; productionVideoAssetUrl?: string }
export interface ReferenceSummary { id: string; name: string; category: string; description: string; version: number; status: string; accent: string; lockedConstraint: string; visualVariant: number; imageAssetId?: string; imageUrl?: string }
export interface ReferenceVersionSummary { id: string; referenceId: string; version: number; description: string; lockedConstraint: string; imageAssetId?: string; imageUrl?: string; contentHash: string; ratifiedAt: string }
/**
 * A library authority as the active project sees it. The import fields are what make
 * the row actionable: absent means importable, present and behind means pullable.
 */
export interface LibraryAuthoritySummary { id: string; slug: string; name: string; category: string; version: number; description: string; lockedConstraint: string; accent: string; visualVariant: number; imageUrl?: string; updatedAt: string; importedAsReferenceId?: string; importedVersion?: number; updateAvailable: boolean }
export interface LibraryAuthorityVersionSummary { id: string; libraryAuthorityId: string; version: number; description: string; lockedConstraint: string; imageUrl?: string; contentHash: string; ratifiedAt: string; originProjectId?: string }
export interface CommentSummary { id: string; shotId: string; version: number; x: number; y: number; body: string; state: string; createdAt: string; referenceId?: string; referenceVersion?: number }
/**
 * A review note on one asset revision. Image notes are pins (x/y); video and
 * audio notes may name a moment; model notes may name the orbit camera they
 * were written from; any non-image note may be about the whole asset.
 */
export interface AssetReviewNoteSummary {
  id: string; assetId: string; x: number; y: number; body: string; state: string; createdAt: string
  anchor: 'Point' | 'Time' | 'View' | 'None'
  timeSeconds?: number | null; viewYaw?: number | null; viewPitch?: number | null
}
/** Whether a person has said an asset revision is fit to ship. */
export type AssetReviewDecision = 'Pending' | 'Approved' | 'ChangesRequested'
/** What to hand to a game: one collection, or chosen assets (each shipped as its current revision). */
export interface ShipAssetsRequest { collectionId?: string; assetIds?: string[]; includePending: boolean; target?: string }
/** A configured destination folder, named in workstation settings; the browser can only pick one by name. */
export interface ShippingTargetSummary { name: string; path: string; available: boolean; problem: string | null }
export interface ShipmentItemPreview { assetId: string; revisionId: string; displayName: string; kind: 'Image' | 'Video' | 'Audio' | 'Model'; decision: AssetReviewDecision; ships: boolean; reason: string | null }
export interface ShipmentPreview { sourceName: string; includePending: boolean; items: ShipmentItemPreview[]; shipCount: number; skippedCount: number }
export interface ShipmentReceipt { shipmentId: string; target: string | null; folder: string | null; bundleName: string; itemCount: number; skippedCount: number; files: string[]; createdAt: string }
export interface JobSummary { id: string; shotId: string; shotCode: string; kind: string; state: 'Queued' | 'Running' | 'Completed' | 'Failed' | 'Cancelled'; progress: number; phase: string; backend: string; createdAt: string; completedAt?: string; error?: string; manifestId?: string; adapterId?: string; outputAssetId?: string; outputAssetUrl?: string; providerRequestId?: string; attempt: number; retryOfJobId?: string; lastHeartbeatAt?: string; workType: 'Shot' | 'Asset' | 'Voice' | 'Music' | 'VoiceDesign' | 'SceneRender' | 'Film'; acknowledgedAt?: string; warning?: string }
export interface FilmExportRequest { fades: boolean; captions: boolean; normalizeLoudness: boolean }
export interface FilmShotSource { shotId: string; code: string; title: string; durationFrames: number; source: 'Production' | 'Take' | 'Still' | 'Missing'; detail: string; assetId?: string }
export interface FilmExportStatus { canRender: boolean; detail: string; totalFrames: number; framesPerSecond: number; deliveryWidth: number; deliveryHeight: number; shots: FilmShotSource[]; audioClips: number; captions: number; approvedShots: number }
export interface StudioSnapshot { project: ProjectSummary; shots: ShotSummary[]; references: ReferenceSummary[]; comments: CommentSummary[]; jobs: JobSummary[]; serverTime: string; demoMode: boolean }
export interface IntegrationSummary { id: string; name: string; state: 'Connected' | 'Ready' | 'NeedsSetup' | 'Offline' | 'Protected'; headline: string; detail: string; endpoint?: string; canInspect: boolean; canSubmit: boolean; checkedAt: string }
export interface CodexAssistResponse { mode: string; headline: string; message: string; findings: string[]; suggestedActions: string[]; live: boolean; completedAt: string }
export interface ImprovedGenerationDirection { originalText: string; improvedText: string; summary: string; live: boolean }
export interface ShotIntentSuggestion { title: string; description: string; durationFrames: number; camera: string; action: string; referenceIds: string[]; constraints: string[]; live: boolean; detail: string }
export interface SketchPoint { x: number; y: number; pressure: number }
export interface SketchInkLayer { id: string; name: string; visible: boolean; locked: boolean; opacity: number }
export interface SketchBrush { layerId: string; opacity: number; erase: boolean; canvasWidth: number }
export interface SketchStroke { id: string; points: SketchPoint[]; color: string; width: number; brush?: SketchBrush }
export interface SketchLabel { id: string; x: number; y: number; text: string }
export type SketchObjectKind = 'Human' | 'Chair' | 'Table' | 'Doorway' | 'Arrow' | 'Block'
export interface SketchJoint { name: string; x: number; y: number }
export interface PosePresetSummary { id: string; name: string; joints: SketchJoint[]; createdAt: string }
export interface SketchObject {
  id: string
  kind: SketchObjectKind
  x: number
  y: number
  width: number
  height: number
  rotation: number
  color: string
  label: string
  pose: string
  facing: string
  build: string
  identityMode: string
  fullBody: boolean
  characterReferenceId?: string
  wardrobeReferenceId?: string
  joints: SketchJoint[]
}
export interface SketchContent { strokes: SketchStroke[]; labels: SketchLabel[]; objects: SketchObject[]; layers?: SketchInkLayer[] }
export interface SketchDocumentSummary { id: string; shotId: string; revision: number; creativeBrief: string; content: SketchContent; underlayAssetId?: string; compositionAssetId?: string; contentHash: string; updatedAt: string }
export interface FrameMarkupSummary { id: string; shotId: string; version: number; revision: number; strokes: SketchStroke[]; contentHash: string; updatedAt: string }
export type ContinuityCheckState = 'Pass' | 'Info' | 'Review' | 'Block'
export interface ContinuityCheckSummary { id: string; shotId: string; state: ContinuityCheckState; category: string; title: string; detail: string; evidence: string; requiresVisualReview: boolean }
export interface ShotContinuityReport { shotId: string; shotCode: string; version: number; gateState: string; checks: ContinuityCheckSummary[]; evaluatedAt: string; scopeNote: string }
export type VisualAuditSeverity = 'Review' | 'Block'
export type VisualCorrectionRoute = 'RefineCurrent' | 'RebuildFromSketch'
export type VisualReconciliationAction = 'FixImage' | 'AdoptImage' | 'DecideLater'
export interface VisualAuditFindingSummary { id: string; category: string; severity: VisualAuditSeverity; title: string; contractExpectation: string; observedImage: string; confidence: number; suggestedRoute: VisualCorrectionRoute; fixInstruction: string }
export interface ShotContractProposal { description: string; action: string; constraints: string[]; referenceIds: string[]; rationale: string }
export interface VisualAuditDecisionSummary { findingId: string; action: VisualReconciliationAction; moreDetails: string }
export interface ShotVisualAuditSummary { id: string; shotId: string; shotVersion: number; assetId: string; assetHash: string; contractHash: string; state: string; gateState: string; summary: string; findings: VisualAuditFindingSummary[]; decisions: VisualAuditDecisionSummary[]; adoptedShotProposal?: ShotContractProposal; createdAt: string; completedAt?: string; scopeNote: string }
export interface VisualReconciliationPlan { audit: ShotVisualAuditSummary; contractApplied: boolean; requiresImageGeneration: boolean; imageRoute?: VisualCorrectionRoute; generationDirection: string; updatedShot?: ShotSummary; detail: string }
export type TimelineTrackKind = 'Dialogue' | 'Voice' | 'Music' | 'Effects'
export interface TimelineClipSummary { id: string; track: TimelineTrackKind; label: string; startFrame: number; durationFrames: number; trimStartSeconds: number; volume: number; assetId?: string; assetUrl?: string; voiceProfileId?: string; text: string; createdAt: string; updatedAt: string }
export type VoiceProfileKind = 'ProviderPreset' | 'ConsentedClone'
export interface VoiceProfileSummary { id: string; name: string; kind: VoiceProfileKind; provider: string; providerVoiceId: string; characterName: string; consentAttestation: string; consentedAt?: string; createdAt: string; characterReferenceId?: string; sampleAssetId?: string; sampleAssetUrl?: string }
export interface VoiceAuditionSummary { assetId: string; assetUrl: string; providerVoiceId: string; seed: number; calibrationText: string; direction: string; model: string }
export interface VoiceSynthesisStatus { enabled: boolean; credentialConfigured: boolean; canSynthesize: boolean; model: string; detail: string; localCanSynthesize: boolean; localModel?: string; localDetail?: string }
export interface VoiceSynthesisResult { clip: TimelineClipSummary; model: string; providerRequestId?: string; providerCallMade: boolean }
export interface MusicGenerationStatus { enabled: boolean; endpointAllowed: boolean; serviceReachable: boolean; canCompose: boolean; canRender: boolean; detail: string; model: string; device: string }
export interface MusicSection { id: string; type: string; bars: number; lyrics: string; chords: string[]; melody: string }
export interface MusicCompositionDocument { title: string; description: string; style: string; tempo: number; meter: string; key: string; sections: MusicSection[]; performancePrompt: string }
export interface MusicRenderSummary { id: string; jobId: string; assetId: string; assetUrl: string; renderer: string; settingsJson: string; createdAt: string }
export interface MusicCompositionRevisionSummary { id: string; revisionNumber: number; parentRevisionId?: string; editSummary: string; composition: MusicCompositionDocument; abcNotation: string; contentHash: string; planArtifactManifestJson: string; createdAt: string; renders: MusicRenderSummary[] }
export interface MusicCompositionSummary { id: string; title: string; description: string; currentRevisionId: string; currentRevisionNumber: number; createdAt: string; updatedAt: string; revisions: MusicCompositionRevisionSummary[] }
export interface CredentialStatus { isConfigured: boolean; source: string; canManageHere: boolean; detail: string }
/**
 * The generation switches an artist can set from Production setup. `locked`
 * names each setting whose effective value comes from outside the app (an
 * environment variable or command line), so the switch is shown but not live.
 */
export interface GenerationSetup {
  canManageHere: boolean
  comfyUi: { endpoint: string; imagesEnabled: boolean; videoEnabled: boolean; cutoutEnabled: boolean; newAngleEnabled: boolean; blockoutMotionEnabled: boolean; locked: string[] }
  codex: { oneClickImages: boolean; locked: string[] }
  /** V01b · the hosted Meta Muse Video 2 route: off by default, and usable only with a saved key too. */
  meta?: { museVideoEnabled: boolean; locked: string[] } | null
}
export interface GenerationSetupChange { comfyUiEndpoint: string; comfyUiImagesEnabled: boolean; comfyUiVideoEnabled: boolean; codexOneClickImages: boolean; comfyUiCutoutEnabled?: boolean; comfyUiNewAngleEnabled?: boolean; comfyUiBlockoutMotionEnabled?: boolean; metaMuseVideoEnabled?: boolean }
export interface ComfyUiMissingModel { file: string; node: string; folder: string }
/** What Cut out can do for one picture, from ComfyUI's own lists. Nothing is sent to ask. */
export interface ImageCutoutReadiness { assetId: string; canCutOut: boolean; state: 'Ready' | 'Off' | 'NeedsSetup' | 'Missing' | 'Unknown' | 'NotAPicture'; detail: string; model?: string; missingNodes: string[]; missingModels: ComfyUiMissingModel[] }
export interface ComfyUiWorkflowReadiness { route: string; workflow: string; kind: 'Image' | 'Video'; state: 'Ready' | 'Missing' | 'Mismatch' | 'Unknown'; detail: string; missingNodes: string[]; missingModels: ComfyUiMissingModel[]; /** Required inputs the workflow leaves out, as NodeType.input. */ missingInputs?: string[] | null }
export interface ComfyUiConnectionTest { reachable: boolean; detail: string; workflows?: ComfyUiWorkflowReadiness[] }
export interface AudioMasteringStatus { toolAvailable: boolean; clipsWithMedia: number; guideClips: number; canMix: boolean; detail: string }
export interface PairingStatusSummary { lanEnabled: boolean; isLoopback: boolean; isPaired: boolean; workstation: string; pairingCode?: string; codeExpiresAt?: string; securityNote: string }
export interface BackupStatus { databaseIntegrity: string; assetCount: number; assetBytes: number; policy: string; scheduled: boolean; retainedBackups: number; latestBackupAt?: string; lastAttemptAt?: string; lastSuccessAt?: string; lastResult: string; lastError?: string; backupRootWritable: boolean; backupOverdue: boolean; backupHealth: 'Disabled' | 'Failed' | 'Overdue' | 'Running' | 'Healthy' }
export interface GenerationQueueStatus { queued: number; running: number; failed: number; oldestQueuedAt?: string; checkedAt: string }
export interface RuntimeReadinessCheck { id: string; state: 'Ready' | 'Failed' | 'Degraded' | 'Disabled'; detail: string; required: boolean }
export interface BuildIdentity { version: string; commit: string; builtAtUtc: string; channel: string }
export interface RuntimeReadinessSummary { status: 'Ready' | 'Degraded' | 'NotReady'; checks: RuntimeReadinessCheck[]; queue: GenerationQueueStatus; checkedAt: string; build: BuildIdentity }
export interface ProductionExportReadiness { canExportProduction: boolean; blockers: string[]; warnings: string[]; shotCount: number; ratifiedShotCount: number; openNoteCount: number; activeJobCount: number; examinedAt: string }
export interface AuthorityBinding { id: string; name: string; category: string; version: number }
export interface GenerationManifestSummary { id: string; shotId: string; shotCode: string; shotVersion: number; sketchId: string; sketchRevision: number; route: GenerationRoute; purpose: GenerationPurpose; state: 'Prepared' | 'Dispatched' | 'Completed' | 'Failed' | 'Cancelled'; creativeBrief: string; authorities: AuthorityBinding[]; constraints: string[]; manifestHash: string; providerCallMade: boolean; compositionAssetId?: string; compositionAssetHash?: string; createdAt: string; lastFrameAssetId?: string; lastFrameAssetHash?: string; videoQuality?: VideoQuality; videoSeed?: number; videoTakeId?: string; promotedFromJobId?: string }
export interface AssetSummary { id: string; projectId: string; kind: 'Image' | 'Video' | 'Audio' | 'Model'; originalFileName: string; mimeType: string; bytes: number; width?: number; height?: number; durationSeconds?: number; contentHash: string; contentUrl: string; createdAt: string; displayName: string; collectionId?: string; tags: string[]; notes: string; source: string; isArchived: boolean; updatedAt: string; revisionFamilyId?: string; revisionNumber?: number; isCurrentRevision: boolean; parentAssetId?: string; revisionPrompt: string; revisionEngine: string; preparationAcceptedAt?: string; preparationAcceptedBy: string; preparationAcceptanceNote: string; preparationTopologyChanged: boolean
  /** A person's decision about this revision, why, and when; and the send-back it answers, if any. */
  reviewDecision: AssetReviewDecision; reviewNote: string; reviewDecidedAt?: string | null
  /** The image this asset was made from, such as a model's concept art. */
  referenceAssetId?: string | null
  reviewAnswersAssetId?: string | null; reviewAnswersNote: string }
export interface AssetCollectionSummary { id: string; projectId: string; name: string; color: string; sortOrder: number; assetCount: number; createdAt: string; updatedAt: string }
/** Where one asset is actually used, across shots, scenes and clip bindings. */
export interface AssetUsageSummary { assetId: string; shots: number; scenes: number; clips: number; where: string[]; performances?: number }
export interface AssetPlacementSummary { id: string; assetId: string; shotId: string; shotCode: string; shotTitle: string; role: string; createdAt: string }
export interface AssetGenerationReference { id: string; assetId: string; label: string; detail: string; imageUrl: string; source: 'Shot' | 'Asset' | 'Authority' }
export interface RevisionGenerationSource { label: string; version: number; description: string; lockedConstraint: string; imageAssetId?: string; imageUrl?: string; visualVariant: number }
export interface AssetGenerationDraft { id: string; padProjectId?: string; paperAspect?: number; name: string; initialPrompt: string; route: 'fast' | 'precision'; underlayAssetId?: string; references: AssetGenerationReference[]; destination?: 'asset' | 'authority'; revisionSource?: RevisionGenerationSource; revisionFamilyId?: string; parentAssetId?: string }
/** `hosted` marks a hosted video destination (V01b): prepared from a reviewed plan, sent only on an upload approval. */
export interface GenerationAdapterSummary { id: string; name: string; kind: string; state: string; detail: string; canDispatch: boolean; routes: GenerationRoute[]; purposes: GenerationPurpose[]; hosted?: boolean }
export interface DraftWorkflowSummary { id: string; name: string; mode: string; summary: string; usesComposition: boolean; capabilities: string[]; maxReferenceImages: number }
export interface GenerationPreflightReference { id: string; name: string; category: string; version: number; hasApprovedImage: boolean; willBindVisually: boolean; detail: string }
export interface GenerationPreflightCheck { state: 'Pass' | 'Review' | 'Block'; title: string; detail: string }
export interface GenerationPreflightSummary { manifestId: string; manifestHash: string; adapterId: string; adapterName: string; route: string; purpose: string; workflowId: string; workflowName: string; workflowCapabilities: string[]; maxReferenceImages: number; hasComposition: boolean; references: GenerationPreflightReference[]; constraints: string[]; deliveryWidth: number; deliveryHeight: number; framesPerSecond: number; colorSpace: string; audioSampleRate: number; checks: GenerationPreflightCheck[]; ready: boolean }
export interface CandidateVersionSummary { id: string; shotId: string; version: number; stage: ShotStage; approval: ApprovalState; isCurrent: boolean; assetId?: string; assetUrl?: string; sourceManifestId?: string; createdAt: string; supersededAt?: string; width?: number; height?: number }

export interface WebMcpEnvelope<T = unknown> { ok: boolean; status: string; code: string; message: string; retryable: boolean; data?: T }
export interface ShotRevisionProposalSummary { id: string; shotId: string; baseVersion: number; creativeDirection: string; rationale: string; desiredMediaType: 'Image' | 'Video'; authorityIds: string[]; noteIds: string[]; preservedConstraints: string[]; state: 'Pending' | 'Accepted' | 'Rejected' | 'Applied'; createdAt: string; updatedAt: string; decidedAt?: string; appliedAt?: string }
/** What applying an accepted proposal hands to the ordinary revision surface. Never a provider call. */
export interface ShotRevisionInstructions { proposal: ShotRevisionProposalSummary; instructions: { shotId: string; code: string; baseVersion: number; direction: string; rationale: string; desiredMediaType: 'Image' | 'Video'; preservedConstraints: string[]; targetedNotes: { id: string; x: number; y: number; body: string; authorityId?: string; authorityVersion?: number }[]; generationAuthorized: boolean; note: string } }
/** What the artist currently has on screen in the Shot workspace. */
export interface DirectorShotView { kind: 'shot'; shotId: string; displayedVersion: number; archived: boolean; directorMode?: boolean; tool?: string }
/** What the artist has open in the Scene workspace: which object is selected, which reference is being read, and whether the view has a saved service-side counterpart. */
export interface DirectorSceneView {
  kind: 'scene'; sceneId: string; instanceId?: string; referenceAssetId?: string; directorMode?: boolean; dirty: boolean; time: number
  /** P05 · the selected actor's Performance panel: the revision it shows, the range it binds a proposal to, and whether it holds unsaved edits. */
  performance?: DirectorPerformanceView
}
export interface DirectorPerformanceView {
  instanceId: string; sceneVersion: number; revision: number; payloadHash: string | null
  rangeStart: number; rangeEnd: number; dirty: boolean
}
/** The exact library revision on screen. Comparison views cannot yield a single-frame observation. */
export interface DirectorAssetView { kind: 'asset'; assetId: string; contentHash: string; directorMode: boolean; comparing: boolean }
export type DirectorViewQuery = DirectorShotView | DirectorSceneView | DirectorAssetView
/** Where a scene's inspection camera sits. Orbit values, so a saved view reopens exactly. */
export interface SceneCameraSummary { yaw: number; pitch: number; distance: number; target: number[]; fieldOfView: number }
/** A scene's basic lighting: one key direction plus ambient fill. */
export interface ScenePointLightSummary { id: string; name: string; position: [number, number, number]; color: string; intensity: number; distance: number; castShadow: boolean }
export interface SceneEnvironmentSummary {
  keyIntensity: number; keyYaw: number; keyPitch: number; ambientIntensity: number
  keyColor?: string; ambientColor?: string; backgroundColor?: string; exposure?: number
  cinematic?: boolean; showGrid?: boolean; pointLights?: ScenePointLightSummary[] | null
}
/** Simple geometry standing in for an object that has no library model yet. */
/**
 * Stand-in geometry. Only a Person has a pose, one of the presets in
 * scenePoses.ts. Only a Card shows a picture: the library image it cites, and
 * the URL and content hash the service describes it with.
 *
 * A Person may be cast (sceneCast.ts): an identity mode other than the default
 * "Unique person", the character an exact character carries, and an appearance
 * or role it wears. A Card's role is "Replace" when the finished frame renders
 * the subject it stands in for; the default background plate is left out.
 */
export interface ScenePlaceholderSummary {
  shape: 'Box' | 'Cylinder' | 'Sphere' | 'Plane' | 'Person' | 'Card'; size: number[]; pose?: string | null
  imageAssetId?: string | null; imageUrl?: string | null; imageContentHash?: string | null
  identityMode?: string | null; characterReferenceId?: string | null; wardrobeReferenceId?: string | null
  cardRole?: string | null
  /** A Person's custom pose, a turn at every joint; absent for a preset, which pose names. */
  joints?: Partial<JointTurns> | null
}
/** One placed object: either pinned to an exact model revision or drawn as a placeholder, never both. */
export interface SceneInstanceSummary {
  id: string; assetId: string | null; name: string
  position: number[]; rotation: number[]; scale: number[]
  assetName: string; revisionNumber: number; contentUrl: string | null
  available: boolean; archived: boolean; dimensions: number[]
  placeholder?: ScenePlaceholderSummary | null
  /** What this object is for, and the plan that put it here. Both server-owned. */
  role?: string | null; planId?: string | null
  /** This object's own clip and playback settings, or its own rigid motion. Never both. */
  clip?: SceneClipBindingSummary | null
  motion?: SceneRigidMotionSummary | null
}
/** One object in a construction plan read off a reference. */
export interface SceneBlockoutItemSummary {
  id: string; role: string; matchAssetId: string | null; matchAssetName: string | null
  placeholder: ScenePlaceholderSummary | null
  position: number[]; rotation: number[]; scale: number[]
  motionIntent: string; confidence: 'Certain' | 'Approximate' | 'Occluded'; note: string
  instanceId: string | null
}
/** A reviewable construction plan. It builds nothing until the artist approves it. */
export interface SceneBlockoutPlanSummary {
  id: string; referenceAssetId: string; referenceName: string; referenceContentHash: string
  referenceUrl: string | null; referenceChanged: boolean
  title: string; summary: string; state: 'Pending' | 'Rejected' | 'Applied'
  camera: SceneCameraSummary; assumptions: string[]; uncertainties: string[]
  items: SceneBlockoutItemSummary[]; sceneId: string | null; sceneName: string | null
  createdAt: string; decidedAt?: string; appliedAt?: string
}
export interface SceneSummary { id: string; name: string; version: number; camera: SceneCameraSummary; environment: SceneEnvironmentSummary; instances: SceneInstanceSummary[]; updatedAt: string }
export interface SceneListItem { id: string; name: string; version: number; instanceCount: number; updatedAt: string }
export interface SceneShotBindingSummary {
  id: string; sceneId: string; sceneName: string; sceneVersion: number
  shotId: string; shotCode: string; shotVersion: number; camera: SceneCameraSummary
  startTime: number; endTime: number; stillTime: number
  deliveryWidth: number; deliveryHeight: number; framesPerSecond: number; colorSpace: string
  snapshotHash: string; stillAssetId: string; stillAssetUrl: string; createdAt: string
}
/**
 * One object as a scene still shows it, worked out by the service from the
 * still's frozen snapshot. Placement and size are fractions of the frame
 * (0,0 top left) for the part the frame shows; cropped names the frame edges
 * it crosses, and 'camera' when part of it is behind the lens.
 */
export interface SceneBlockingObjectSummary {
  instanceId: string; name: string; kind: ScenePlaceholderSummary['shape'] | 'Model'
  centreAcross: number; centreDown: number; width: number; height: number; cropped: string[]
  pose?: string; facing?: string | null; fullBody?: boolean
  identityMode?: string; characterReferenceId?: string; wardrobeReferenceId?: string; cardRole?: string
  movesDuringShot: boolean
  /** For a custom pose: the limbs that differ from pose, the preset it is closest to. */
  poseChanges?: string[]
  /** For an object turning on a pivot: the still's time, in seconds, its placement was worked out at. */
  placedAt?: number
}
/** What a render from one scene still would tell the generator about its objects. Read-only. */
export interface SceneBlockingContractSummary {
  bindingId: string; sceneId: string; sceneName: string; sceneVersion: number; shotCode: string; snapshotHash: string
  objects: SceneBlockingObjectSummary[]; omitted: { instanceId: string; name: string; reason: string }[]
  grounds: string[]; contract: string
}
/** One engine a render from blockout can use, and the reference images it would receive. Reading it prepares nothing. */
export interface SceneBlockoutEngineSummary {
  adapterId: string; name: string; canDispatch: boolean; detail: string
  maxReferenceImages: number; references: GenerationPreflightReference[]
}
/** What Render from blockout would use for one scene still. A currentSceneVersion above sceneVersion means the scene was saved after the still; null means the scene is gone. */
export interface SceneBlockoutRenderPlanSummary {
  bindingId: string; shotId: string; sceneId: string; sceneVersion: number; currentSceneVersion?: number | null
  engines: SceneBlockoutEngineSummary[]
  /** Finished drafts from this scene's other stills that this still can be rendered to match, newest first. */
  startDrafts?: SceneBlockoutStartDraftSummary[] | null
  /** The start draft the engines' lists assume; it is attached first. */
  startCandidateId?: string | null
}
/** A finished draft of this shot rendered from another still of the same scene. */
export interface SceneBlockoutStartDraftSummary {
  candidateId: string; version: number; bindingId: string; stillTime: number; assetId: string; assetUrl: string
}
/** A start draft and the end rendered to match it, with a brief of what moved between their stills. Reading it saves nothing. */
export interface SceneBlockoutPairSummary {
  startCandidateId: string; startVersion: number; startBindingId: string; startStillTime: number
  endCandidateId: string; endVersion: number; endBindingId: string; endStillTime: number
  motionBrief: string
}
/** The animated blockout take a plan follows, as it was rendered; pinned when the shot's saved choice names it. */
export interface BlockoutMotionTakeSummary {
  jobId: string; assetId: string; bindingId: string
  framesPerSecond: number; frameCount: number; seconds: number; completedAt?: string | null
  contentHash?: string | null; pinned?: boolean
}
/** One picture H3 would receive, by the tag its prompt calls it. */
export interface BlockoutMotionPictureSummary { tag: string; name: string; role: string; referenceId?: string | null; assetId?: string | null }
/**
 * What Follow blockout motion would send: the take, whether it is re-encoded
 * to 24 fps first, how many of its frames H3 reads, the pictures in tag order,
 * and what travels as text only. Refusal says why it cannot be prepared yet.
 * Reading it saves nothing.
 */
export interface BlockoutMotionPlanSummary {
  enabled: boolean; take?: BlockoutMotionTakeSummary | null; reencode: boolean
  referenceFrames: number; framesRead: number
  pictures: BlockoutMotionPictureSummary[]; textOnly: string[]; refusal?: string | null
}
/**
 * V01: the take a shot's video follows, pinned by the artist, and where it
 * would be made. The range is [fromFrame, toFrame); revision guards stale saves.
 */
export interface ShotVideoChoiceSummary {
  revision: number; mode: string; renderJobId: string; assetId: string; contentHash: string; bindingId: string
  fromFrame: number; toFrame: number; destinationId: string; savedAt?: string | null
}
/** One finished blockout take of the shot a guide could pin. */
export interface VideoGuideTakeSummary {
  renderJobId: string; assetId: string; contentHash: string; bindingId: string; sceneVersion: number; bindingShotVersion: number
  framesPerSecond: number; frameCount: number; seconds: number; completedAt?: string | null; pinned: boolean; newest: boolean
}
/** One file a destination would receive, in the order it receives them. */
export interface VideoPlanMediaSummary { role: string; kind: string; name: string; tag?: string | null; contentHash?: string | null; silent: boolean }
export type VideoPlanStatus = 'Ready' | 'NeedsDecision' | 'Unavailable'
/**
 * What one destination would make from the pinned performance, from local
 * data only. Nothing is uploaded, queued or spent; canPrepare says whether
 * this build can prepare a packet for it at all.
 */
export interface VideoPlanSummary {
  profileId: string; name: string; shortName: string; model: string; locality: 'Local' | 'Remote'; status: VideoPlanStatus; remedy?: string | null
  followsPerformance: boolean; canPrepare: boolean; prepareNote?: string | null
  intentDigest: string; profileDigest: string; planDigest: string
  guideHash?: string | null; guideFrames: number; guideFramesRead: number; unreadGuideFrames: number; transformation?: string | null
  nativeWidth: number; nativeHeight: number; framesPerSecond: number; outputFrames: number; outputSeconds: number; deliveryFrames: number
  deliveryWidth: number; deliveryHeight: number; deliveryConversion: string
  sends: VideoPlanMediaSummary[]; wordsOnly: string[]; unsupported: string[]; exposure: string; approvals: string[]
  seed: boolean; estimatedUsdCents?: number | null; pricingDate?: string | null; retention?: string | null
  /** The engine that would make it, when this build has one. */
  adapterId?: string | null
}
/** The plans for every registered destination from one guide, the takes to choose from, and the saved choice. */
export interface ShotVideoPlansSummary {
  shotId: string; shotVersion: number; intentDigest: string; guide?: VideoGuideTakeSummary | null; guidePinned: boolean
  takes: VideoGuideTakeSummary[]; choice?: ShotVideoChoiceSummary | null; plans: VideoPlanSummary[]; refusal?: string | null
}
/** V01a · one file in an exported guide folder. */
export interface VideoGuideExportFileSummary { path: string; role: string; sha256: string; bytes: number }
/** V01a · a take returned from a tool outside Framewright: typed settings unverified, picture facts probed, never current by itself. */
export interface VideoTakeImportSummary {
  id: string; returnId: string; assetId: string; contentUrl: string; contentHash: string; attempt: number; tool: string; settings: string
  width: number; height: number; framesPerSecond: number; frameCount: number; durationSeconds: number; origin: string; notes: string[]
  createdAt: string; duplicate: boolean
}
/** V01a · an exported guide, its return ID, and why it can no longer take a return, if it cannot. */
export interface VideoGuideExportSummary {
  returnId: string; shotId: string; shotCode: string; shotVersion: number; guideRenderJobId: string; guideContentHash: string
  framesPerSecond: number; frameCount: number; destination: string; manifestHash: string; files: VideoGuideExportFileSummary[]
  downloadUrl: string; stale?: string | null; takes: VideoTakeImportSummary[]; createdAt: string
}
export interface ShotVideoGuideExportsSummary { shotId: string; exports: VideoGuideExportSummary[] }
/** V01a · what a frozen H3 follow packet would give H3, read offline. */
export interface H3PacketDiagnosticsSummary {
  manifestId: string; schemaVersion: number; adapterId: string; framesRead: number; unreadFrames: number; referenceFrames: number
  outputFrames: number; holdFramesForFullRead?: number | null; coverage: string; promptTags: string[]
  media: { tag: string; role: string; assetId: string; contentHash: string; present: boolean; hashMatches: boolean }[]
  workflowSha256?: string | null; checks: { name: string; passed: boolean; detail: string }[]; providerCallMade: boolean
}
/** V01b · one file a hosted attempt uploads, exactly as frozen: role, tag, the name it is sent under, size and hash. */
export interface HostedUploadFileSummary { role: string; tag: string; name: string; sentAs: string; kind: 'video' | 'image'; assetId: string; bytes: number; sha256: string }
/** V01b · what approving a hosted attempt sends, to whom, for about how much, bound to one frozen packet. */
export interface HostedVideoConsentSummary {
  manifestId: string; manifestHash: string; shotCode: string; provider: string; model: string; endpointHost: string
  files: HostedUploadFileSummary[]; totalBytes: number; estimatedUsdCents: number; pricingDate?: string | null
  notices: string[]; prompt: string; consentDigest: string; canGenerate: boolean; blocked?: string | null
}
/** V01b · a hosted attempt as Framewright recorded it: its own state, the provider's words, and the take it brought back. */
export interface HostedVideoTakeSummary {
  jobId: string; manifestId: string; manifestHash: string; state: JobSummary['state']; progress: number; phase: string; error?: string | null
  remoteVideoId?: string | null; remoteStatus?: string | null; editingAssetId?: string | null; editingUrl?: string | null
  originalAssetId?: string | null; originalUrl?: string | null; estimatedUsdCents: number; actualUsage?: string | null
  stale: boolean; origin: string; createdAt: string; completedAt?: string | null
  /** Which destination made it: its profile id, its name, and who received the files. */
  profileId: string; destination: string; provider: string
}
export interface ShotHostedVideoTakesSummary { shotId: string; takes: HostedVideoTakeSummary[] }
/** A resumable exact-frame take being assembled from an accepted scene still. */
export interface SceneRenderSummary {
  jobId: string; manifestId: string; bindingId: string
  sceneId: string; shotId: string; shotCode: string; sourceShotVersion: number
  state: 'Queued' | 'Running' | 'Completed' | 'Failed' | 'Cancelled'
  progress: number; phase: string; error?: string
  width: number; height: number; framesPerSecond: number; frameCount: number
  startTime: number; endTime: number
  startCamera: SceneCameraSummary; endCamera: SceneCameraSummary
  missingFrames: number[]; encoder: string; manifestHash: string
  attempt: number; retryOfJobId?: string
  outputAssetId?: string; outputAssetUrl?: string; promoted: boolean
}
export interface SceneRenderFrameReceipt {
  jobId: string; frameIndex: number; contentHash: string; alreadyPresent: boolean
  uploadedFrames: number; frameCount: number
}
/** A note on one scene object, bound to the revision it was measured against. */
export interface SceneAnnotationSummary {
  id: string; sceneId: string; instanceId: string; assetId: string; instanceName: string
  anchor: number[]; camera: SceneCameraSummary; body: string; state: string
  stale: boolean; orphaned: boolean; createdAt: string
}
/** A staged change to exactly one instance. */
export interface SceneProposalSummary {
  id: string; sceneId: string; instanceId: string; instanceName: string; baseSceneVersion: number
  direction: string; rationale: string
  position: number[] | null; rotation: number[] | null; scale: number[] | null
  state: 'Pending' | 'Accepted' | 'Rejected' | 'Applied'
  createdAt: string; decidedAt?: string; appliedAt?: string
}
/** One material as the model inspector reports it. */
export interface ModelMaterialSummary {
  name: string; textured: boolean; alphaMode: string; doubleSided: boolean
  /** 0 is solid. Above 0 the material transmits, which glTF records as an extension rather than an alpha mode. */
  transmission: number
}
/** The supported GLB subset and the ceilings that refuse a model before it loads. */
export interface ModelSupportLimits { maxBytes: number; maxVertices: number; maxTriangles: number; maxEmbeddedTextureBytes: number; maxNodes: number; maxMaterials: number; maxImages: number; supportedRequiredExtensions: string[] }
/** One bone of a stored rig, with its rest pose as the file holds it. */
export interface ModelBoneSummary {
  name: string; parent: string | null; depth: number
  restTranslation: number[]; restRotation: number[]; restScale: number[]; restWorldPosition: number[]
}
/**
 * What is known about a stored model's rig. `animationReady` is the only claim
 * anything may act on, and it is true solely when a documented body profile is
 * matched and every check passed.
 */
export interface ModelRigSummary {
  hasSkeleton: boolean; profileId: string; profileName: string; profileMatched: boolean
  missingBones: string[]; unexpectedBones: string[]
  skinCount: number; boneCount: number; skinnedVertexCount: number; maxInfluencesPerVertex: number
  bones: ModelBoneSummary[]
  transformsFinite: boolean; bindPoseValid: boolean; skinWeightsValid: boolean; skinWeightsChecked: number
  findings: string[]; animationReady: boolean
}
/** Where a rig's bones land under one pose, bound to the exact model revision. */
export interface RigPoseSummary {
  assetId: string; contentHash: string; profileId: string
  joints: { bone: string; parent: string | null; position: number[]; restPosition: number[] }[]
}
/**
 * Whether model generation can run here, and whether it is allowed to.
 * Capability and permission are separate answers.
 */
export interface ModelGenerationReadiness {
  installed: boolean; commissioned: boolean; canRun: boolean
  compilerVersion: string | null; checkout: string | null; blender: string | null
  missing: string[]; detail: string; sizes: ModelSizeChoice[] | null
  colours: ModelColourChoice[] | null
  /** How close the camera will get; hero is offered only where the compiler can paint a head on its own. */
  details: ModelDetailChoice[] | null
  /** The Blender Framewright hands the compiler, its version, and how it was found. */
  blenderInstall?: BlenderInstallSummary | null
  /** True when the compiler decides a generated model's triangle budget itself, before painting. */
  remeshDecidesBudget?: boolean
  /** True when preparing a painted model re-bakes its paint after the reduction and compares it with the original. */
  preparationKeepsPaint?: boolean
  /** Present when the compiler can paint a large prop again in sections: the lengths sent, and what it costs. */
  paintSections?: ModelSectionsOffer | null
  /** The ways of making the shape this compiler can run: hunyuan3d, and pixal3d where its whole route can. */
  engines?: ModelEngineChoice[] | null
  pixalGeometryChecks?: boolean
  pixalSolidExport?: boolean
  pixalMounts?: boolean
  /** True when this compiler builds a rig on joints a person placed. */
  rigTakesJoints?: boolean
}
/** A way of making the shape, in an artist's terms, and what it costs. */
export interface ModelEngineChoice { engine: string; description: string; cost: string }
/** What painting in sections means here: the lengths this studio sends the compiler, and the cost in a sentence. */
export interface ModelSectionsOffer { minimumLengthMetres: number; sectionMetres: number; maximumSections: number; cost: string }
/**
 * Whether one model revision can be painted again in sections, and what it
 * costs, answered before anything is queued. A refusal is one plain sentence.
 */
export interface ModelSectionPaintPlan {
  assetId: string; canQueue: boolean; refusal: string | null; cost: string
  longestMetres: number; materialCount: number
  referenceAssetId: string | null; referenceName: string | null
  minimumLengthMetres: number; sectionMetres: number; maximumSections: number
}
/**
 * Which Blender the compiler is given. An explicit setting or environment
 * variable is used as given; otherwise Framewright looks on PATH and in the
 * usual install places, and takes the first one that answers --version.
 */
export interface BlenderInstallSummary {
  executable: string | null; version: string | null
  source: 'setting' | 'environment' | 'path' | 'program-files' | 'microsoft-store' | 'steam' | 'applications' | 'system' | 'none' | 'disabled'
  foundBy: string; override: string; problem: string | null
}
/**
 * What the Reference Asset Compiler says a model should cost at runtime, for
 * its name and measured size. When it cannot say, there is no number at all.
 */
export interface ModelTriangleBudget {
  assetId: string; triangleCount: number
  state: 'Decided' | 'NotInstalled' | 'Outdated' | 'Refused'
  detail: string | null
  role: string | null; roleReason: string | null; sizeClass: string | null; longestMetres: number | null
  /** Null for a character, which takes the rig route instead. */
  triangleBudget: number | null
  maximumP99Metres: number | null; maximumMaxMetres: number | null
  ladder: number[] | null; summary: string | null
}
export interface ModelDetailChoice { detail: string; description: string; cost: string }
/** The fixed views one preparation rendered, of the source and of what it made. */
export interface ModelPreparationEvidence {
  jobId: string; sourceAssetId: string | null; derivativeAssetId: string | null
  source: ModelPreparationViews | null; derivative: ModelPreparationViews | null
  /** A rig's pose suite and landmark overlays, when the job rigged a humanoid. */
  deformation?: ModelPreparationViews | null
}
export interface ModelPreparationViews { step: string; sourceSha256: string; views: ModelPreparationView[] }
export interface ModelPreparationView { view: string; pass: string; url: string; sha256: string }
/** A colour a model's glass might have been painted, named the way a person would. */
export interface ModelColourChoice { colour: string; description: string }
/** How big a thing is, said as where it comes up to on a person. */
export interface ModelSizeChoice { size: string; description: string; metres: number }
/** One reusable clip a model carries, as its file declares it. */
export interface ModelClipSummary {
  name: string; duration: number; channelCount: number
  targetBones: string[]; paths: string[]; movesRoot: boolean
  supported: boolean; findings: string[]
  /** Every topmost bone crosses the ground together, so a scene takes the travel off all of them. */
  sharedTravel?: boolean
}
/** A clip bound to one object, with that object's own playback settings. */
export interface SceneClipBindingSummary {
  clipAssetId: string; clipName: string; clipAssetName: string | null
  start: number; end: number; speed: number; time: number; loop: boolean
  rootMotion: 'Hold' | 'Offset'
  /**
   * The scene-motion rules the binding plays under (sceneMotion.ts): 1 for a
   * binding saved before scene motion, which keeps its root travel inside the
   * pose as it was drawn; 2 for scene motion, 3 for shared travel. A scene always reports it; a
   * snapshot written before it existed has none and is version 1.
   */
  motionVersion?: 1 | 2 | 3
}
/** A rigid part turning about a pivot declared in its own space. No skeleton. */
export interface SceneRigidMotionSummary {
  pivot: number[]; axis: 'X' | 'Y' | 'Z'
  fromRadians: number; toRadians: number; seconds: number; pingPong: boolean
  /**
   * The rules the swing plays under: 1 for one saved before the hinge was the object's own, 2 for
   * its own hinge. A scene always reports it. Left out, in a snapshot or a save, it is 1.
   */
  motionVersion?: 1 | 2
}
/** Where one object sits at one exact time, calculated by the service. */
export interface SceneMotionSampleSummary {
  sceneId: string; instanceId: string; instanceName: string; time: number
  kind: 'Character' | 'RigidPart' | 'Static'
  joints: { bone: string; parent: string | null; position: number[]; restPosition: number[]; worldPosition?: number[] | null }[]
  rootOffset: number[]; rootMotion: 'Hold' | 'Offset'
  position: number[]; rotation: number[]; angle: number
  scale?: number[] | null; clipTime?: number | null; cycle?: number | null
  phase?: 'Playing' | 'Looping' | 'Holding' | null; motionVersion?: 1 | 2 | 3 | null
}

/** Every object in one scene version at one scene time, as the viewport draws it. */
export interface SceneMotionEvaluationSummary {
  sceneId: string; sceneVersion: number; time: number; instances: SceneMotionSampleSummary[]
}

/** P02 · one named beat at a whole frame of the performance (frame 0 is scene time 0). */
export interface PerformanceEventV1 { id: string; name: string; frame: number }
/** The one clip span a performance holds in this build: the actor's own clip binding, over the whole timeline. */
export interface PerformanceSpanV1 {
  id: string; clipAssetId: string; clipName: string; sourceIn: number; sourceOut: number; speed: number; loop: boolean
  rootMotion: 'Hold' | 'Offset'; motionVersion: number; startFrame: number; endFrame: number
}
export type PerformanceEffector = 'RightHand' | 'LeftHand' | 'RightFoot' | 'LeftFoot'
/** A hand or sole held on a point of another object, in that object's own space (metres), for a frame interval. */
export interface PerformanceContactV1 {
  id: string; effector: PerformanceEffector; propInstanceId: string; propAssetId: string | null
  localTarget: number[]; startFrame: number; endFrame: number; toleranceMm: number
}
export interface PerformanceCastV1 { identityMode: string; characterReferenceId: string | null; wardrobeReferenceId: string | null }
export interface PerformanceLocksV1 { contactWindows: boolean; propAnchors: boolean; camera: boolean; timing: boolean; casting: boolean }
/** The versioned content of one performance revision ("framewright.performance/1"). */
export interface ScenePerformancePayloadV1 {
  schema: string; framesPerSecond: number; durationFrames: number
  spans: PerformanceSpanV1[]; events: PerformanceEventV1[]; contacts: PerformanceContactV1[]
  cast: PerformanceCastV1; locks: PerformanceLocksV1; rationale: string
}
export interface ScenePerformanceRevisionSummary {
  revision: number; kind: 'Save' | 'Undo'; origin: string; restoresRevision: number | null
  changes: string[]; payloadHash: string; sceneVersion: number; createdAt: string
}
/**
 * An actor's performance, or the read-only projection of its clip binding
 * (source "Clip binding", revision 0) when it has none yet.
 */
export interface ScenePerformanceSummary {
  id: string | null; sceneId: string; instanceId: string; instanceName: string; sceneVersion: number
  revision: number; source: 'Performance' | 'Clip binding'; readOnly: boolean
  payload: ScenePerformancePayloadV1; payloadHash: string | null
  findings: string[]; history: ScenePerformanceRevisionSummary[]
  /** The revision an undo would restore; null when the head is where the performance starts. */
  undoRestores?: number | null
}
/** P05 · one beat, contact or span in a proposal's diff, as it reads before and after. */
export interface PerformanceDiffItemV1 { id: string; label: string; change: 'Added' | 'Removed' | 'Changed'; before: string | null; after: string | null }
export interface PerformanceProposalDiffV1 {
  changes: string[]; events: PerformanceDiffItemV1[]; contacts: PerformanceDiffItemV1[]; spans: PerformanceDiffItemV1[]
  preservedLocks: string[]; unchangedOutsideRange: boolean
}
export type PerformanceProposalOrigin = 'manual' | 'mcp' | 'webmcp'
/**
 * P05 · a staged change to one actor's performance over one frame range,
 * bound to the scene version, revision and payload hash it was made on. It
 * writes nothing until the artist applies it.
 */
export interface ScenePerformanceProposalSummary {
  id: string; sceneId: string; instanceId: string; instanceName: string
  baseSceneVersion: number; baseRevision: number; basePayloadHash: string
  rangeStart: number; rangeEnd: number; observedTime: number | null; camera: SceneCameraSummary | null
  origin: PerformanceProposalOrigin | string; rationale: string
  state: 'Pending' | 'Applied' | 'Rejected' | 'Stale'; staleReason: string | null
  payload: ScenePerformancePayloadV1; payloadHash: string; diff: PerformanceProposalDiffV1
  appliedRevision: number | null; createdAt: string; decidedAt: string | null
}
/**
 * P04 · the cleared motion libraries this workstation holds, the actions they
 * cover, and whether the compiler can make a candidate. Feet, speeds and events
 * are the library's declarations, not measurements.
 */
export interface MotionDeclaredEventSummary { name: string; sourceSeconds: number }
export interface MotionActionSourceSummary {
  libraryId: string; clip: string; sourceIn: number; sourceOut: number
  entryFoot: string; exitFoot: string; declaredSpeedCmPerSecond: number
  declaredEvents: MotionDeclaredEventSummary[]; available: boolean; unavailable: string | null
}
export interface MotionActionSummary {
  id: string; label: string; targetKind: 'None' | 'Point' | 'Anchor'; variations: string[]
  sources: MotionActionSourceSummary[]; available: boolean; unavailable: string | null
}
export interface MotionLibrarySummary {
  id: string; name: string; licenseId: string; sampleRate: number; rig: string
  available: boolean; problems: string[]; effectors: string[]
}
export interface MotionLibraryOverview {
  /** assembles: the compiler offers animation-sequence, so an attempt compiles the whole plan into one clip. */
  compiler: { available: boolean; unavailable: string | null; version: string | null; assembles: boolean; assemblyUnavailable: string | null }
  libraries: MotionLibrarySummary[]; actions: MotionActionSummary[]
  maxSpans: number; maxOverlapFrames: number; assemblyNote: string
}
export interface MotionPlanSpanRequest { actionId: string; startFrame: number; endFrame: number }
export interface MotionPlanSpanSummary {
  index: number; actionId: string; actionLabel: string; startFrame: number; endFrame: number
  clip: string; sourceIn: number; sourceOut: number; entryFoot: string; exitFoot: string
  holdsContact: boolean; compiled: boolean
}
export interface MotionTransitionSummary { from: number; to: number; label: string; overlapFrames: number; ok: boolean; verdict: string }
export interface MotionPlanVerdict {
  ok: boolean; spans: MotionPlanSpanSummary[]; transitions: MotionTransitionSummary[]
  contactSpan: number | null; problems: string[]; notes: string[]; assemblyNote: string
}
export interface MotionFootSlideSummary { foot: string; bone: string; planted: boolean; slideCm: number | null; sourceSlideCm: number | null }
/** One hand-over in the assembled clip, as the compiler measured it. */
export interface MotionSequenceTransitionSummary {
  from: number; to: number; label: string; startFrame: number; endFrame: number
  poseGapStartCm: number; poseGapEndCm: number; poseGapJoint: string
  velocityJumpCmPerSecond: number; velocityJumpJoint: string; velocityJumpFrame: number
  sourcesVelocityJumpCmPerSecond: number; allowedVelocityJumpCmPerSecond: number
  feet: MotionFootSlideSummary[]; rootGapCm: number; headingGapDegrees: number; passed: boolean
}
/** The clip the compiler assembled from the whole plan. */
export interface MotionSequenceSummary { clip: string; totalFrames: number; root: string; transitions: MotionSequenceTransitionSummary[]; receiptSha256: string }
export interface MotionContactMeasureSummary {
  tangentialDriftMm: number; penetrationMm: number; separationMm: number; worstDriftAtSeconds: number
  samples: number; passed: boolean; driftToleranceMm: number; penetrationToleranceMm: number
}
export interface MotionCandidateEventSummary { id: string; name: string; frame: number; sourceSeconds: number; outputFrame: number | null; covered: boolean; note: string | null }
export interface MotionCandidateInputsSummary {
  effector: string; effectorName: string; anchorId: string; anchorCm: number[]; adjustCm: number[]; surfaceNormal: number[]
  clip: string; clipStartFrame: number; sampleRate: number; framesPerSecond: number; blendSeconds: number
  driftToleranceMm: number; penetrationToleranceMm: number; coordinates: string
}
export type MotionCandidateState = 'Queued' | 'Running' | 'Completed' | 'Refused' | 'Failed' | 'Interrupted'
/** One owned compiler attempt: frozen inputs, the compiler's answer, and the artist's final decision. */
export interface MotionCandidateSummary {
  id: string; sceneId: string; instanceId: string; number: number; correctionOf: string | null
  state: MotionCandidateState; progress: string; refusal: string | null; failure: string | null
  sceneVersion: number; performanceRevision: number; contactId: string; libraryId: string; libraryName: string
  plan: MotionPlanSpanSummary[]; transitions: MotionTransitionSummary[]; assemblyNote: string
  inputs: MotionCandidateInputsSummary
  baseline: MotionContactMeasureSummary | null; candidate: MotionContactMeasureSummary | null
  events: MotionCandidateEventSummary[]
  onlyChainChanged: boolean | null; modelPreserved: boolean | null; skeletonBones: number | null
  clipAssetId: string | null; clipName: string | null; clipContentHash: string | null; receiptSha256: string | null
  adopted: boolean; decision: 'Pending' | 'Approved' | 'Rejected'; decisionNote: string | null; decidedAt: string | null
  stale: boolean; staleReason: string | null; usedInRevision: number | null
  createdAt: string; updatedAt: string
  /** True when the attempt compiled the whole plan into one clip from frame 0. */
  assembled: boolean; sequence: MotionSequenceSummary | null
}
export interface UsedMotionCandidateSummary { attempt: MotionCandidateSummary; scene: SceneSummary; performance: ScenePerformanceSummary }
/** G02 · one event as a motion package carries it: its kind and its exact time in the clip, numerator / denominator seconds. */
export interface MotionPackageEventSummary { name: string; kind: string; kindFixed: boolean; numerator: number; denominator: number; seconds: number }
/** One file of a motion package, by its package-relative path. */
export interface MotionPackageFileSummary { path: string; sha256: string; bytes: number }
export interface MotionPackageSummary {
  id: string; attemptId: string; attemptNumber: number; state: string; progress: string; refusal?: string | null; failure?: string | null
  packageId: string; clipId: string; clipName: string; revision: number; skeletonProfile: string; licenseId: string; weightCurve: string
  events: MotionPackageEventSummary[]; inputsHash: string; manifestSha256?: string | null; receiptSha256?: string | null
  files: MotionPackageFileSummary[]; bytes: number; adopted: boolean; reused: boolean; createdAt: string; completedAt?: string | null
}
export interface MotionPackageExportsSummary {
  attemptId: string; attemptNumber: number; exportable: boolean; unavailable?: string | null; compilerVersion?: string | null
  defaultClipName: string; skeletonProfile: string; licenseId: string; weightCurve: string
  events: MotionPackageEventSummary[]; choosableKinds: string[]; packages: MotionPackageSummary[]
}
/** What the artist reads about a stored model, measured from the stored bytes. */
export interface ModelProfileSummary {
  assetId: string; displayName: string; contentHash: string; bytes: number; contentUrl: string
  container: string; specificationVersion: string; generator: string
  nodeCount: number; meshCount: number; primitiveCount: number; vertexCount: number; triangleCount: number
  imageCount: number; embeddedTextureBytes: number; binaryChunkBytes: number
  declaredExtensions: string[]; requiredExtensions: string[]
  materials: ModelMaterialSummary[]
  boundsMin: number[]; boundsMax: number[]; dimensions: number[]
  limits: ModelSupportLimits
  rig?: ModelRigSummary | null
  clips?: ModelClipSummary[] | null
  /** Which TEXCOORD_n channels the geometry carries, and how many primitives carry none. */
  uvChannels?: number[] | null
  primitivesWithoutUvs: number
}
export interface AgentActivityEntry { id: number; tool: string; state: 'Running' | 'Succeeded' | 'Failed' | 'Cancelled'; message: string; at: string }
// Sound review: the sounds a MOSS list asks for, the takes MOSS wrote, and a
// person's decision on each sound (the asset review values: Approved is
// accepted, ChangesRequested is rejected).
export interface SfxTakeSummary { sha256: string; runId: string; fileName: string; takeNumber: number; seed?: number | null; durationSeconds: number; loop: boolean; prompt: string; createdAt?: string | null; audioUrl: string; afterRejection: boolean }
export interface SfxSoundSummary { name: string; category: string; prompt: string; seconds?: number | null; loop: boolean; variations?: number | null; onList: boolean; generated: boolean; decision: AssetReviewDecision; storedDecision: AssetReviewDecision; note: string; decidedAt?: string | null; acceptedTakeSha256?: string | null; answersNote: string; cueFileName: string; takes: SfxTakeSummary[] }
export interface SfxReviewSources { listPath: string; takeRoots: string[]; exportPath: string }
export interface SfxReviewCounts { total: number; pending: number; approved: number; changesRequested: number; notGenerated: number }
export interface SfxReviewBoard { sources: SfxReviewSources; listError?: string | null; manifestErrors: string[]; counts: SfxReviewCounts; sounds: SfxSoundSummary[] }
export interface SfxExportResult { exportPath: string; written: { sound: string; cueFileName: string; takeSha256: string; path: string }[]; missing: string[]; manifestPath: string }

/* ── Rig & Animate ──────────────────────────────────────────────────────
   A limb's direction is [out, up, forward], where out is away from the body on
   its own side; a turn is [lean forward, turn left, lean left] in degrees. */
export type Triple = [number, number, number]
export interface CharacterArmPose { upper?: Triple | null; fore?: Triple | null; hand?: Triple | null; curl?: number | null }
export interface CharacterLegPose { foot?: Triple | null; thigh?: Triple | null; shin?: Triple | null; pitch?: number | null; kneeOut?: number | null }
export interface CharacterPose {
  hips?: Triple | null; hipsTurn?: Triple | null; spine?: Triple | null; head?: Triple | null
  leftArm?: CharacterArmPose | null; rightArm?: CharacterArmPose | null; leftLeg?: CharacterLegPose | null; rightLeg?: CharacterLegPose | null
}
export type MotionEase = 'smooth' | 'linear' | 'in' | 'out' | 'hold'
export interface CharacterMotionKey { time: number; pose: CharacterPose; ease?: MotionEase | null }
export interface CharacterMotionScript { name?: string | null; duration: number; loop: boolean; keys: CharacterMotionKey[] }
export interface CharacterMotionSource { motion?: string; clip?: string; clipAssetId?: string; pose?: CharacterPose; script?: CharacterMotionScript }
export type CharacterPart = 'hips' | 'leftHand' | 'rightHand' | 'leftFoot' | 'rightFoot'
export interface CharacterListItem {
  assetId: string; familyId: string; name: string; revisionNumber: number; isCurrentRevision: boolean
  hasSkeleton: boolean; jointCount: number; clipCount: number; revisionEngine?: string | null; createdAt: string
}
export interface CharacterMotionSummary { id: string; name: string; kind: 'Test pose' | 'Test motion'; description: string; duration: number; loop: boolean }
export interface CharacterClipSummary {
  assetId: string; name: string; duration: number; inThisModel: boolean; supported: boolean; findings: string[]
  script?: CharacterMotionScript | null; madeBy?: string | null
}
export interface CharacterFinding { level: 'problem' | 'watch' | 'info'; what: string; where: string; from?: number | null; to?: number | null; amount?: number | null; unit?: string | null }
export interface CharacterHandle { part: CharacterPart; node: number; position: Triple }
export interface CharacterDetail {
  assetId: string; name: string; contentHash: string; contentUrl: string; revisionNumber: number; isCurrentRevision: boolean
  hasSkeleton: boolean; animationReady: boolean; profileName: string; fingerprint?: string | null; rigFindings: string[]
  humanoid: boolean; notHumanoid?: string | null; bones: Record<string, string>
  heightMetres: number; legMetres: number; armMetres: number; forward: Triple
  checks: CharacterFinding[]; motions: CharacterMotionSummary[]; clips: CharacterClipSummary[]; handles: CharacterHandle[]; lines: [number, number][]
  /** A rig being made from this model right now. */
  rigJobId?: string | null
  /** How this rig can be put right, when it can. */
  repair?: CharacterRepair | null
}
/** A joint a person may put where it belongs, and the joints of the back or neck carried along with it. */
export interface CharacterPlacedJoint { role: string; words: string; node: number; position: Triple; followers: { node: number; position: Triple; share: number }[] }
export interface CharacterRepair { unriggedAssetId?: string | null; unriggedRevision?: number | null; problem?: string | null; joints: CharacterPlacedJoint[] }
/** What someone saw wrong, or what an assistant suggests, with the pose, moment and side it was seen from. */
export interface CharacterNote {
  id: string; assetId: string; revisionNumber: number; body: string; state: string; createdAt: string; viewYaw?: number | null; viewPitch?: number | null
  context: { part?: string | null; source?: CharacterMotionSource | null; time?: number | null; byAssistant: boolean; joints?: Record<string, Triple> | null }
}
export interface CharacterNoteRequest { body: string; part?: string; source?: CharacterMotionSource; time?: number; viewYaw?: number; viewPitch?: number }
export interface CharacterNodeTrack { node: number; bone: string; rotations: number[]; translations?: number[] | null; scales?: number[] | null }
export interface CharacterMotionFrames { name: string; framesPerSecond: number; frameCount: number; duration: number; loop: boolean; tracks: CharacterNodeTrack[]; notes: string[]
  /** For a motion that goes somewhere: where on the ground it has got to at each frame, x and z. */
  journey?: number[][] | null }
export interface CharacterPoseResult { pose: CharacterPose; tracks: CharacterNodeTrack[]; handles: CharacterHandle[]; notes: string[] }
export interface CharacterMotionReport { name: string; duration: number; frameCount: number; clean: boolean; findings: CharacterFinding[]; measured: string }
