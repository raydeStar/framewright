import type { ComfyUiConnectionTest, GenerationSetup, GenerationSetupChange, ImageCutoutReadiness, AssetCollectionSummary, AssetPlacementSummary, AssetUsageSummary, AssetSummary, AudioMasteringStatus, BackupStatus, CandidateVersionSummary, CodexAssistResponse, CommentSummary, CredentialStatus, DraftWorkflowSummary, FrameMarkupSummary, GenerationAdapterSummary, GenerationManifestSummary, GenerationPreflightSummary, GenerationPurpose, GenerationRoute, ImprovedGenerationDirection, IntegrationSummary, JobSummary, LibraryAuthoritySummary, LibraryAuthorityVersionSummary, MusicCompositionDocument, MusicCompositionSummary, MusicGenerationStatus, MusicSection, PairingStatusSummary, PortableProjectImportSummary, PosePresetSummary, ProductionExportReadiness, ProjectDeletionSummary, ProjectInterviewProposal, ProjectListItem, ProjectSummary, ReferenceSummary, ReferenceVersionSummary, RuntimeReadinessSummary, ShotContinuityReport, ShotIntentSuggestion, ShotRevisionProposalSummary, ShotSummary, ShotVisualAuditSummary, SketchContent, SketchDocumentSummary, SketchJoint, SketchStroke, StudioSnapshot, TimelineClipSummary, TimelineTrackKind, VisualReconciliationAction, VisualReconciliationPlan, VoiceAuditionSummary, VoiceProfileKind, VoiceProfileSummary, VoiceSynthesisStatus, WebMcpEnvelope } from './types'
import type { CharacterDetail, CharacterListItem, CharacterMotionFrames, CharacterMotionReport, CharacterMotionScript, CharacterMotionSource, CharacterNote, CharacterNoteRequest, CharacterPart, CharacterPose, CharacterPoseResult, Triple } from './types'
import type { CameraMove } from './cameraMove'
import type { NewAngleTilt, NewAngleZoom } from './newAngle'
import type { FilmExportRequest, FilmExportStatus, SfxExportResult, SfxReviewBoard, SfxSoundSummary } from './types'
import type { AssetReviewDecision, AssetReviewNoteSummary, ShipAssetsRequest, ShipmentPreview, ShipmentReceipt, ShippingTargetSummary, DirectorAssetView, DirectorShotView, ModelGenerationReadiness, ModelPreparationEvidence, ModelProfileSummary, ModelSectionPaintPlan, ModelTriangleBudget, RigPoseSummary, SceneBlockoutPlanSummary, SceneClipBindingSummary, SceneMotionEvaluationSummary, SceneMotionSampleSummary, ScenePlaceholderSummary, SceneRigidMotionSummary, SceneAnnotationSummary, SceneCameraSummary, SceneEnvironmentSummary, SceneListItem, SceneProposalSummary, SceneRenderFrameReceipt, SceneRenderSummary, SceneShotBindingSummary, SceneBlockingContractSummary, SceneBlockoutPairSummary, SceneBlockoutRenderPlanSummary, SceneSummary, ShotRevisionInstructions, BlockoutMotionPlanSummary, ShotVideoChoiceSummary, ShotVideoPlansSummary, ShotVideoGuideExportsSummary, VideoGuideExportSummary, VideoTakeImportSummary, H3PacketDiagnosticsSummary, ScenePerformancePayloadV1, ScenePerformanceSummary, HostedVideoConsentSummary, ShotHostedVideoTakesSummary, ScenePerformanceProposalSummary, MotionLibraryOverview, MotionPlanSpanRequest, MotionPlanVerdict, MotionCandidateSummary, UsedMotionCandidateSummary, MotionPackageExportsSummary, MotionPackageSummary } from './types'

export class ApiError extends Error { constructor(message: string, public status: number) { super(message); this.name = 'ApiError' } }

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(url, { ...init, headers: { 'Content-Type': 'application/json', ...init?.headers } })
  if (!response.ok) {
    const text = await response.text()
    let problem: { error?: string; title?: string } | undefined
    try { problem = JSON.parse(text) as { error?: string; title?: string } } catch { /* Non-JSON errors are still useful to the operator. */ }
    throw new ApiError(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`, response.status)
  }
  if (response.status === 204) return undefined as T
  return response.json() as Promise<T>
}

async function optionalRequest<T>(url: string): Promise<T | null> {
  const response = await fetch(url, { headers: { 'Content-Type': 'application/json' } })
  if (response.status === 204 || response.status === 404) return null
  if (!response.ok) {
    const text = await response.text()
    throw new Error(text || `${response.status} ${response.statusText}`)
  }
  const text = await response.text()
  return text ? JSON.parse(text) as T : null
}

async function uploadProjectPackage(file: File): Promise<PortableProjectImportSummary> {
  const form = new FormData()
  form.append('file', file)
  const response = await fetch('/api/projects/import', { method: 'POST', body: form })
  if (!response.ok) {
    const text = await response.text()
    let problem: { error?: string; title?: string } | undefined
    try { problem = JSON.parse(text) as { error?: string; title?: string } } catch { /* A corrupt proxy response is still shown verbatim. */ }
    throw new ApiError(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`, response.status)
  }
  return response.json() as Promise<PortableProjectImportSummary>
}

/** The shot view an agent is asking about, as query parameters the service can re-derive state from. */
function directorQuery(view: DirectorShotView) {
  const parameters = new URLSearchParams({ shotId: view.shotId, displayedVersion: String(view.displayedVersion), archivedPreview: String(view.archived) })
  if (view.directorMode !== undefined) parameters.set('directorMode', String(view.directorMode))
  if (view.tool) parameters.set('tool', view.tool)
  return parameters.toString()
}

export const studioApi = {
  webMcpContext: (selectedShotId?: string, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/context${selectedShotId ? `?selectedShotId=${encodeURIComponent(selectedShotId)}` : ''}`, { signal }),
  webMcpAssetContext: (view: DirectorAssetView, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/director/assets/${view.assetId}/context?contentHash=${encodeURIComponent(view.contentHash)}&directorMode=${view.directorMode}`, { signal }),
  webMcpAssetObservation: (view: DirectorAssetView, stateToken: string, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/director/assets/${view.assetId}/observation?contentHash=${encodeURIComponent(view.contentHash)}&stateToken=${encodeURIComponent(stateToken)}`, { signal }),
  webMcpDirectorContext: (view: DirectorShotView, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/director/context?${directorQuery(view)}`, { signal }),
  webMcpDirectorObservation: (view: DirectorShotView, stateToken: string, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/director/observation?${directorQuery(view)}&stateToken=${encodeURIComponent(stateToken)}`, { signal }),
  webMcpShots: (offset = 0, limit = 10, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/shots?offset=${offset}&limit=${limit}`, { signal }),
  webMcpSceneAssets: (search = '', offset = 0, limit = 10, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/scene-assets?search=${encodeURIComponent(search)}&offset=${offset}&limit=${limit}`, { signal }),
  webMcpProjectImages: (search = '', offset = 0, limit = 10, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/images?search=${encodeURIComponent(search)}&offset=${offset}&limit=${limit}`, { signal }),
  webMcpShot: (shotId: string, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/shots/${shotId}`, { signal }),
  webMcpContinuity: (shotId: string, signal?: AbortSignal) => request<WebMcpEnvelope<ShotContinuityReport>>(`/api/webmcp/shots/${shotId}/continuity`, { signal }),
  webMcpProposals: (shotId?: string, signal?: AbortSignal) => request<WebMcpEnvelope<ShotRevisionProposalSummary[]>>(`/api/webmcp/proposals${shotId ? `?shotId=${encodeURIComponent(shotId)}` : ''}`, { signal }),
  webMcpPropose: (body: { shotId: string; expectedVersion: number; creativeDirection: string; rationale: string; desiredMediaType: 'image' | 'video'; authorityIds: string[]; noteIds: string[]; preservedConstraints: string[]; observedStateToken: string; idempotencyKey: string }, signal?: AbortSignal) => request<WebMcpEnvelope<ShotRevisionProposalSummary>>('/api/webmcp/proposals', { method: 'POST', body: JSON.stringify(body), signal }),
  webMcpEditProposal: (id: string, body: { creativeDirection: string; rationale: string; desiredMediaType: 'Image' | 'Video' }, signal?: AbortSignal) => request<WebMcpEnvelope<ShotRevisionProposalSummary>>(`/api/webmcp/proposals/${id}`, { method: 'PUT', body: JSON.stringify(body), signal }),
  webMcpAcceptProposal: (id: string, signal?: AbortSignal) => request<WebMcpEnvelope<ShotRevisionProposalSummary>>(`/api/webmcp/proposals/${id}/accept`, { method: 'POST', signal }),
  webMcpRejectProposal: (id: string, signal?: AbortSignal) => request<WebMcpEnvelope<ShotRevisionProposalSummary>>(`/api/webmcp/proposals/${id}/reject`, { method: 'POST', signal }),
  webMcpApplyProposal: (id: string, signal?: AbortSignal) => request<WebMcpEnvelope<ShotRevisionInstructions>>(`/api/webmcp/proposals/${id}/apply`, { method: 'POST', signal }),
  webMcpJob: (id: string, signal?: AbortSignal) => request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/jobs/${id}`, { signal }),
  snapshot: () => request<StudioSnapshot>('/api/studio'),
  pairingStatus: () => request<PairingStatusSummary>('/api/pairing/status'),
  rotatePairing: () => request<PairingStatusSummary>('/api/pairing/start', { method: 'POST' }),
  revokePairing: () => request<PairingStatusSummary>('/api/pairing/revoke', { method: 'POST' }),
  claimPairing: (code: string) => request<PairingStatusSummary>('/api/pairing/claim', { method: 'POST', body: JSON.stringify({ code }) }),
  integrations: () => request<IntegrationSummary[]>('/api/integrations'),
  openAiCredentialStatus: () => request<CredentialStatus>('/api/credentials/openai'),
  generationSetup: () => request<GenerationSetup>('/api/setup/generation'),
  saveGenerationSetup: (body: GenerationSetupChange) => request<GenerationSetup>('/api/setup/generation', { method: 'PUT', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  testComfyUi: (endpoint: string) => request<ComfyUiConnectionTest>('/api/setup/comfyui/test', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify({ endpoint }) }),
  saveOpenAiCredential: (apiKey: string) => request<CredentialStatus>('/api/credentials/openai', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify({ apiKey }) }),
  deleteOpenAiCredential: () => request<CredentialStatus>('/api/credentials/openai', { method: 'DELETE', headers: { 'X-Storyboard-Studio': '1' } }),
  // V01b · the Meta key's own slot. Only its status ever comes back.
  metaCredentialStatus: () => request<CredentialStatus>('/api/integrations/meta/credential'),
  saveMetaCredential: (apiKey: string) => request<CredentialStatus>('/api/integrations/meta/credential', { method: 'PUT', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify({ apiKey }) }),
  deleteMetaCredential: () => request<CredentialStatus>('/api/integrations/meta/credential', { method: 'DELETE', headers: { 'X-Storyboard-Studio': '1' } }),
  updateProject: (project: ProjectSummary) => request<ProjectSummary>('/api/project', { method: 'PUT', body: JSON.stringify({ expectedUpdatedAt: project.updatedAt, name: project.name, production: project.production, sequenceCode: project.sequenceCode, sequenceName: project.sequenceName, framesPerSecond: project.framesPerSecond, aspectRatio: project.aspectRatio, deliveryWidth: project.deliveryWidth, deliveryHeight: project.deliveryHeight, colorSpace: project.colorSpace, audioSampleRate: project.audioSampleRate, visualStyle: project.visualStyle, worldCanon: project.worldCanon, promptDirectives: project.promptDirectives, negativeDirectives: project.negativeDirectives }) }),
  projects: () => request<ProjectListItem[]>('/api/projects'),
  projectInterview: (body: { kind: string; look: string; cast: string; locked: string }) => request<ProjectInterviewProposal>('/api/codex/project-interview', { method: 'POST', body: JSON.stringify(body) }),
  createProject: (body: { name: string; production: string; sequenceCode: string; sequenceName: string; framesPerSecond: number; aspectRatio: string; deliveryWidth: number; deliveryHeight: number; colorSpace?: ProjectSummary['colorSpace']; audioSampleRate?: ProjectSummary['audioSampleRate']; visualStyle?: string; worldCanon?: string; promptDirectives?: string; negativeDirectives?: string }) => request<ProjectSummary>('/api/projects', { method: 'POST', body: JSON.stringify(body) }),
  activateProject: (projectId: string) => request<ProjectSummary>(`/api/projects/${projectId}/activate`, { method: 'POST' }),
  deleteProject: (projectId: string, acceptRatifiedLoss = false) => request<ProjectDeletionSummary>(`/api/projects/${projectId}?acceptRatifiedLoss=${acceptRatifiedLoss}`, { method: 'DELETE' }),
  importProject: uploadProjectPackage,
  assetReviewNotes: (assetId: string) => request<AssetReviewNoteSummary[]>(`/api/assets/${assetId}/review-notes`),
  /** An image note needs x/y; a video/audio note may give timeSeconds; a model note may give viewYaw/viewPitch. */
  addAssetReviewNote: (assetId: string, body: { body: string; x?: number; y?: number; timeSeconds?: number; viewYaw?: number; viewPitch?: number }) => request<AssetReviewNoteSummary>(`/api/assets/${assetId}/review-notes`, { method: 'POST', body: JSON.stringify(body) }),
  shippingTargets: () => request<ShippingTargetSummary[]>('/api/shipping/targets'),
  shipPreview: (body: ShipAssetsRequest) => request<ShipmentPreview>('/api/shipping/preview', { method: 'POST', body: JSON.stringify(body) }),
  /** Writes a new bundle folder under a configured destination. */
  ship: (body: ShipAssetsRequest) => request<ShipmentReceipt>('/api/shipping/ship', { method: 'POST', body: JSON.stringify(body) }),
  /** The same bundle as a zip, for a workstation with no destination configured. */
  shipZip: async (body: ShipAssetsRequest) => {
    const response = await fetch('/api/shipping/zip', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
    if (!response.ok) {
      const text = await response.text()
      let problem: { error?: string; title?: string } | undefined
      try { problem = JSON.parse(text) as { error?: string; title?: string } } catch { /* keep the text */ }
      throw new ApiError(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`, response.status)
    }
    const disposition = response.headers.get('Content-Disposition') ?? ''
    const fileName = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition)?.[1] ?? 'framewright-bundle.zip'
    return { blob: await response.blob(), fileName: decodeURIComponent(fileName), items: Number(response.headers.get('X-Framewright-Bundle-Items') ?? 0) }
  },
  /** Approve, send back with a reason, or return an asset revision to Pending. */
  setAssetReview: (assetId: string, decision: AssetReviewDecision, note?: string) => request<AssetSummary>(`/api/assets/${assetId}/review`, { method: 'POST', body: JSON.stringify({ decision, note }) }),
  moveAssetReviewNote: (noteId: string, x: number, y: number) => request<AssetReviewNoteSummary>(`/api/asset-review-notes/${noteId}/position`, { method: 'PUT', body: JSON.stringify({ x, y }) }),
  resolveAssetReviewNote: (noteId: string) => request<AssetReviewNoteSummary>(`/api/asset-review-notes/${noteId}/resolve`, { method: 'POST' }),
  reorderShots: (shotIds: string[]) => request<ShotSummary[]>('/api/shots/order', { method: 'PUT', body: JSON.stringify({ shotIds }) }),
  comment: (shotId: string, body: { x: number; y: number; body: string; referenceId?: string }) => request<CommentSummary>(`/api/shots/${shotId}/comments`, { method: 'POST', body: JSON.stringify(body) }),
  moveComment: (commentId: string, x: number, y: number) => request<CommentSummary>(`/api/comments/${commentId}/position`, { method: 'PUT', body: JSON.stringify({ x, y }) }),
  redirectShot: (shotId: string, direction: string, adapterId?: string, guidanceAssetId?: string, markupRevision?: number) => request<JobSummary>(`/api/shots/${shotId}/redirect`, { method: 'POST', body: JSON.stringify({ direction, adapterId, guidanceAssetId, markupRevision }) }),
  deleteCandidate: (shotId: string, candidateId: string) => request<void>(`/api/shots/${shotId}/candidates/${candidateId}`, { method: 'DELETE' }),
  copyCandidateForward: (shotId: string, candidateId: string, expectedCurrentVersion: number) => request<ShotSummary>(`/api/shots/${shotId}/candidates/${candidateId}/copy-forward`, { method: 'POST', body: JSON.stringify({ expectedCurrentVersion }) }),
  resolveComment: (commentId: string) => request(`/api/comments/${commentId}/resolve`, { method: 'POST' }),
  ratify: (shotId: string, version: number) => request(`/api/shots/${shotId}/ratify`, { method: 'POST', body: JSON.stringify({ expectedVersion: version, reason: 'Approved in Framewright review' }) }),
  codex: (mode: string, message: string, shotId?: string) => request<CodexAssistResponse>('/api/codex/assist', { method: 'POST', body: JSON.stringify({ mode, message, shotId }) }),
  suggestShotIntent: (description: string) => request<ShotIntentSuggestion>('/api/codex/shot-intent', { method: 'POST', body: JSON.stringify({ description }) }),
  improveGenerationDirection: (shotId: string, direction: string, purpose: string) => request<ImprovedGenerationDirection>(`/api/shots/${shotId}/codex/improve-generation-direction`, { method: 'POST', body: JSON.stringify({ direction, purpose }) }),
  sketch: (shotId: string) => optionalRequest<SketchDocumentSummary>(`/api/shots/${shotId}/sketch`),
  saveSketch: (shotId: string, body: { expectedRevision: number; creativeBrief: string; content: SketchContent; underlayAssetId?: string; compositionAssetId?: string }) => request<SketchDocumentSummary>(`/api/shots/${shotId}/sketch`, { method: 'PUT', body: JSON.stringify(body) }),
  posePresets: () => request<PosePresetSummary[]>('/api/pose-presets'),
  createPosePreset: (name: string, joints: SketchJoint[]) => request<PosePresetSummary>('/api/pose-presets', { method: 'POST', body: JSON.stringify({ name, joints }) }),
  deletePosePreset: (id: string) => request<boolean>(`/api/pose-presets/${id}`, { method: 'DELETE' }),
  frameMarkup: (shotId: string, version: number) => optionalRequest<FrameMarkupSummary>(`/api/shots/${shotId}/versions/${version}/markup`),
  saveFrameMarkup: (shotId: string, version: number, expectedRevision: number, strokes: SketchStroke[]) => request<FrameMarkupSummary>(`/api/shots/${shotId}/versions/${version}/markup`, { method: 'PUT', body: JSON.stringify({ expectedRevision, strokes }) }),
  continuity: (shotId: string) => request<ShotContinuityReport>(`/api/shots/${shotId}/continuity`),
  visualAudit: (shotId: string) => optionalRequest<ShotVisualAuditSummary>(`/api/shots/${shotId}/visual-audit`),
  runVisualAudit: (shotId: string, force = false) => request<ShotVisualAuditSummary>(`/api/shots/${shotId}/visual-audit`, { method: 'POST', body: JSON.stringify({ force }) }),
  reconcileVisualAudit: (shotId: string, auditId: string, decisions: { findingId: string; action: VisualReconciliationAction; moreDetails: string }[], applyContract = false) => request<VisualReconciliationPlan>(`/api/shots/${shotId}/visual-audits/${auditId}/reconcile`, { method: 'POST', body: JSON.stringify({ decisions, applyContract }) }),
  timelineClips: () => request<TimelineClipSummary[]>('/api/timeline/clips'),
  saveTimelineClip: (body: { track: TimelineTrackKind; label: string; startFrame: number; durationFrames: number; trimStartSeconds: number; volume: number; assetId?: string; voiceProfileId?: string; text: string; expectedUpdatedAt?: string }, id?: string) => request<TimelineClipSummary>(id ? `/api/timeline/clips/${id}` : '/api/timeline/clips', { method: id ? 'PUT' : 'POST', body: JSON.stringify(body) }),
  deleteTimelineClip: (id: string) => request<void>(`/api/timeline/clips/${id}`, { method: 'DELETE' }),
  voiceProfiles: () => request<VoiceProfileSummary[]>('/api/voice-profiles'),
  createVoiceProfile: (body: { name: string; kind: VoiceProfileKind; provider: string; providerVoiceId: string; characterName: string; characterReferenceId: string; sampleAssetId: string; consentConfirmed: boolean; consentAttestation: string }) => request<VoiceProfileSummary>('/api/voice-profiles', { method: 'POST', body: JSON.stringify(body) }),
  designVoiceAuditions: (referenceId: string, body: { direction: string; calibrationText: string; count: number }) => request<JobSummary>(`/api/references/${referenceId}/voice-auditions`, { method: 'POST', body: JSON.stringify(body) }),
  voiceAuditionResults: (jobId: string) => request<VoiceAuditionSummary[]>(`/api/jobs/${jobId}/voice-auditions`),
  voiceSynthesisStatus: async () => {
    const status = await request<VoiceSynthesisStatus>('/api/voice/synthesis')
    return status.localCanSynthesize ? { ...status, canSynthesize: true, model: status.localModel ?? status.model, detail: status.localDetail ?? status.detail } : status
  },
  synthesizeVoice: (clipId: string, expectedUpdatedAt: string) => request<JobSummary>(`/api/timeline/clips/${clipId}/synthesize`, { method: 'POST', body: JSON.stringify({ expectedUpdatedAt }) }),
  musicStatus: () => request<MusicGenerationStatus>('/api/music/status'),
  musicCompositions: () => request<MusicCompositionSummary[]>('/api/music/compositions'),
  measureMusicReference: (id: string, frames: number) =>
    request<{ lufs: number; truePeakDb: number }>('/api/music/local/references/' + id + '/measure', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify({ frames }) }),
  sketchRecording: (id:string,tempo:number | undefined,meter:string) =>
    request<Pick<MusicCompositionDocument,'tempo'|'meter'|'key'|'sections'>>('/api/music/local/references/'+id+'/sketch',
      { method:'POST',headers:{'X-Storyboard-Studio':'1'},body:JSON.stringify({tempo,meter}) }),
  localMusicStatus: () => request<{ ready: boolean; detail: string; banks?: string[]; bankId?: string }>('/api/music/local/status'),
  planLocalMusic: (body: { composition: MusicCompositionDocument; score?: unknown; compositionId?: string; expectedRevisionId?: string }) =>
    request<MusicCompositionSummary>('/api/music/local/plan', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  renderLocalMusic: (id: string, body: { ensemble?:string; guitarTone?:string; bankId?:string; seed: number; room: number; feeling: number; glue: boolean; gains: Record<string, number> }) =>
    request<JobSummary>('/api/music/revisions/' + id + '/local-render', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  musicComposition: (id: string) => request<MusicCompositionSummary>(`/api/music/compositions/${id}`),
  createMusicComposition: (body: { title: string; description: string; style: string; lyrics?: string; tempo: number; meter: string; key: string; sections?: MusicSection[]; performancePrompt?: string; abcNotation?: string }) => request<MusicCompositionSummary>('/api/music/compositions', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  reviseMusicComposition: (id: string, body: { expectedRevisionId: string; editSummary: string; composition: MusicCompositionDocument; abcNotation: string }) => request<MusicCompositionSummary>(`/api/music/compositions/${id}/revisions`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  editMusicComposition: (id: string, body: { expectedRevisionId: string; instruction: string }) => request<MusicCompositionSummary>(`/api/music/compositions/${id}/edit`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  renderMusicRevision: (revisionId: string) => request<JobSummary>(`/api/music/revisions/${revisionId}/render`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' } }),
  audioMasteringStatus: () => request<AudioMasteringStatus>('/api/export/audio/status'),
  uploadMedia: async (file: File, kind: 'Audio' | 'Video') => {
    const form = new FormData(); form.append('file', file)
    const response = await fetch(`/api/assets/media?kind=${kind}`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
    if (!response.ok) { const text = await response.text(); let problem: { error?: string; title?: string } | undefined; try { problem = JSON.parse(text) } catch { /* keep text */ } throw new Error(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`) }
    return response.json() as Promise<AssetSummary>
  },
  uploadModel: async (file: File) => {
    const form = new FormData(); form.append('file', file)
    const response = await fetch('/api/assets/models', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
    if (!response.ok) { const text = await response.text(); let problem: { error?: string; title?: string } | undefined; try { problem = JSON.parse(text) } catch { /* keep text */ } throw new Error(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`) }
    return response.json() as Promise<AssetSummary>
  },
  modelGenerationReadiness: () => request<ModelGenerationReadiness>('/api/models/generation/readiness'),
  generateModel: (sourceAssetId: string, name: string, size: string, glassColour?: string, detail?: string, headEnd?: string, paintSections?: boolean, engine?: string, seed?: number, up?: string,
    geometry?: { topology: string; sizeM?: number; sizeIs?: string; gameExport?: string; mounts?: { lowerFoot: number[]; upperFoot: number[]; postTop: number[]; riseM: number } }) =>
    request<JobSummary>('/api/models/generation', { method: 'POST', body: JSON.stringify({ sourceAssetId, name, size, glassColour, detail, headEnd, paintSections, engine, seed, up, ...geometry }) }),
  modelProfile: (assetId: string) => request<ModelProfileSummary>(`/api/assets/${assetId}/model-profile`),
  modelPreparationReadiness: () => request<ModelGenerationReadiness>('/api/models/preparation/readiness'),
  /** What the compiler says this model should cost at runtime, from its name and measured size. */
  modelTriangleBudget: (assetId: string) => request<ModelTriangleBudget>(`/api/assets/${assetId}/triangle-budget`),
  /** A null budget is Auto: the compiler decides when the reduction runs. */
  prepareModel: (sourceAssetId: string, name: string, triangleBudget: number | null) =>
    request<JobSummary>('/api/models/preparation', { method: 'POST', body: JSON.stringify({ sourceAssetId, name, triangleBudget }) }),
  modelCullReadiness: () => request<ModelGenerationReadiness>('/api/models/cull/readiness'),
  characters: () => request<CharacterListItem[]>('/api/characters'),
  character: (assetId: string) => request<CharacterDetail>(`/api/characters/${assetId}`),
  /** Works a pose out without keeping it: from a pose, or from one moment of a script, with one part dragged. */
  characterPose: (assetId: string, ask: { pose?: CharacterPose; drag?: { part: CharacterPart; to: Triple }; script?: CharacterMotionScript; time?: number }) =>
    request<CharacterPoseResult>(`/api/characters/${assetId}/pose`, { method: 'POST', body: JSON.stringify(ask) }),
  characterFrames: (assetId: string, source: CharacterMotionSource) =>
    request<CharacterMotionFrames>(`/api/characters/${assetId}/frames`, { method: 'POST', body: JSON.stringify(source) }),
  characterMeasure: (assetId: string, source: CharacterMotionSource) =>
    request<CharacterMotionReport>(`/api/characters/${assetId}/measure`, { method: 'POST', body: JSON.stringify(source) }),
  characterRigCheck: (assetId: string) => request<CharacterMotionReport>(`/api/characters/${assetId}/rig-check`),
  /** The key poses of a built-in motion, to copy and change. */
  characterMotion: (id: string) => request<CharacterMotionScript>(`/api/characters/motions/${id}`),
  /** The same clay sheet an assistant looks at. */
  characterPicture: async (assetId: string, source: CharacterMotionSource, views: string[], stretch: boolean): Promise<Blob> => {
    const response = await fetch(`/api/characters/${assetId}/picture`, {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ source, views, stretch, cellHeight: 360 }) })
    if (!response.ok) throw new ApiError((await response.json().catch(() => ({})) as { error?: string }).error ?? 'That picture could not be drawn.', response.status)
    return response.blob()
  },
  saveCharacterMotion: (assetId: string, name: string, script: CharacterMotionScript, replaces?: string) =>
    request<AssetSummary>(`/api/characters/${assetId}/motions`, { method: 'POST', body: JSON.stringify({ name, script, replaces }) }),
  /** Makes a new rig from the version without a skeleton: with these joints where they were put, or with none to have them all found again. */
  repairCharacter: (assetId: string, joints?: Record<string, Triple>) =>
    request<JobSummary>(`/api/characters/${assetId}/repair`, { method: 'POST', body: JSON.stringify({ joints }) }),
  characterNotes: (assetId: string) => request<CharacterNote[]>(`/api/characters/${assetId}/notes`),
  addCharacterNote: (assetId: string, note: CharacterNoteRequest) =>
    request<CharacterNote>(`/api/characters/${assetId}/notes`, { method: 'POST', body: JSON.stringify(note) }),
  modelRigReadiness: () => request<ModelGenerationReadiness>('/api/models/rig/readiness'),
  rigModel: (sourceAssetId: string, name: string) =>
    request<JobSummary>('/api/models/rig', { method: 'POST', body: JSON.stringify({ sourceAssetId, name }) }),
  /** Whether this revision can be painted again in sections, why not, and what it costs. */
  modelSectionPaint: (assetId: string) => request<ModelSectionPaintPlan>(`/api/assets/${assetId}/section-paint`),
  paintModelInSections: (sourceAssetId: string, name: string) =>
    request<JobSummary>('/api/models/sections', { method: 'POST', body: JSON.stringify({ sourceAssetId, name }) }),
  cullModel: (sourceAssetId: string, name: string, ignoreTransparency: boolean) =>
    request<JobSummary>('/api/models/cull', { method: 'POST', body: JSON.stringify({ sourceAssetId, name, ignoreTransparency }) }),
  preparationEvidence: (jobId: string) => request<ModelPreparationEvidence>(`/api/jobs/${jobId}/preparation-evidence`),
  assetPreparationEvidence: (assetId: string) => request<ModelPreparationEvidence>(`/api/assets/${assetId}/preparation-evidence`),
  setPreparationAcceptance: (assetId: string, accepted: boolean, note: string) =>
    request<AssetSummary>(`/api/assets/${assetId}/preparation-acceptance`, { method: 'POST', body: JSON.stringify({ accepted, note }) }),
  rigPose: (assetId: string, pose: { bone: string; rotation: number[] }[]) =>
    request<RigPoseSummary>(`/api/assets/${assetId}/rig-pose`, { method: 'POST', body: JSON.stringify({ pose }) }),
  scenes: () => request<SceneListItem[]>('/api/scenes'),
  scene: (sceneId: string) => request<SceneSummary>(`/api/scenes/${sceneId}`),
  createScene: (name: string) => request<SceneSummary>('/api/scenes', { method: 'POST', body: JSON.stringify({ name }) }),
  saveScene: (sceneId: string, body: { expectedVersion: number; name: string; camera: SceneCameraSummary; environment: SceneEnvironmentSummary; instances: { id: string; assetId: string | null; name: string; position: number[]; rotation: number[]; scale: number[]; placeholder?: ScenePlaceholderSummary | null; clip?: SceneClipBindingSummary | null; motion?: SceneRigidMotionSummary | null }[] }) =>
    request<SceneSummary>(`/api/scenes/${sceneId}`, { method: 'PUT', body: JSON.stringify(body) }),
  sceneShotStills: (sceneId: string) => request<SceneShotBindingSummary[]>(`/api/scenes/${sceneId}/shot-stills`),
  shotSceneStills: (shotId: string) => request<SceneShotBindingSummary[]>(`/api/shots/${shotId}/scene-stills`),
  sceneStillBlocking: (bindingId: string) => request<SceneBlockingContractSummary>(`/api/scene-stills/${bindingId}/blocking`),
  sceneStillRenderPlan: (bindingId: string, startCandidateId?: string) =>
    request<SceneBlockoutRenderPlanSummary>(`/api/scene-stills/${bindingId}/render-plan${startCandidateId ? `?startCandidateId=${encodeURIComponent(startCandidateId)}` : ''}`),
  // Each end draft rendered to match a start draft, with what moved in words. Read only.
  blockoutPairs: (shotId: string) => request<SceneBlockoutPairSummary[]>(`/api/shots/${shotId}/blockout-pairs`),
  // What Follow blockout motion would send; reading it saves nothing.
  blockoutMotionPlan: (shotId: string, startCandidateId?: string) =>
    request<BlockoutMotionPlanSummary>(`/api/shots/${shotId}/blockout-motion${startCandidateId ? `?startCandidateId=${encodeURIComponent(startCandidateId)}` : ''}`),
  // Freezes a video packet that follows the blockout take; nothing is sent until dispatch.
  prepareBlockoutMotion: (shotId: string, body: { expectedShotVersion: number; motionBrief: string; quality: 'Low' | 'Medium' | 'High'; firstFrameCandidateId?: string; takeId: string; guideRenderJobId?: string; planDigest?: string }) =>
    request<GenerationManifestSummary>(`/api/shots/${shotId}/blockout-motion`, { method: 'POST', body: JSON.stringify(body) }),
  // V01: every registered destination's plan from one guide, from local data only. Reading it saves and sends nothing.
  videoPlans: (shotId: string, query: { expectedShotVersion: number; quality: 'Low' | 'Medium' | 'High'; renderJobId?: string; startCandidateId?: string }) => {
    const params = new URLSearchParams({ expectedShotVersion: String(query.expectedShotVersion), quality: query.quality })
    if (query.renderJobId) params.set('renderJobId', query.renderJobId)
    if (query.startCandidateId) params.set('startCandidateId', query.startCandidateId)
    return request<ShotVideoPlansSummary>(`/api/shots/${shotId}/video-plans?${params.toString()}`)
  },
  // V01a: the manual route. Exporting freezes a folder to download; nothing is uploaded.
  exportVideoGuide: (shotId: string, body: { expectedShotVersion: number; direction: string; guideRenderJobId?: string; destination?: string; firstFrameCandidateId?: string }) =>
    request<VideoGuideExportSummary>(`/api/shots/${shotId}/video-guide-exports`, { method: 'POST', body: JSON.stringify(body) }),
  videoGuideExports: (shotId: string) => request<ShotVideoGuideExportsSummary>(`/api/shots/${shotId}/video-guide-exports`),
  importVideoTake: async (shotId: string, returnId: string, file: File, tool: string, settings: string) => {
    const form = new FormData(); form.append('file', file); form.append('tool', tool); form.append('settings', settings)
    const response = await fetch(`/api/shots/${shotId}/video-guide-exports/${returnId}/takes`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
    if (!response.ok) { const text = await response.text(); let problem: { error?: string; title?: string } | undefined; try { problem = JSON.parse(text) } catch { /* keep text */ } throw new ApiError(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`, response.status) }
    return response.json() as Promise<VideoTakeImportSummary>
  },
  // V01b · freezes a packet for one hosted destination from its reviewed plan; nothing is uploaded.
  prepareHostedVideo: (shotId: string, profileId: string, body: { expectedShotVersion: number; motionBrief: string; firstFrameCandidateId?: string; guideRenderJobId?: string; planDigest?: string; takeId?: string }) =>
    request<GenerationManifestSummary>(`/api/shots/${shotId}/hosted-video/${encodeURIComponent(profileId)}`, { method: 'POST', body: JSON.stringify(body) }),
  // V01b · every file, the estimate and the notices for one frozen packet. Reading it sends nothing.
  hostedConsent: (manifestId: string) => request<HostedVideoConsentSummary>(`/api/manifests/${manifestId}/hosted-consent`),
  // V01b · the artist's approval of that exact list: uploading and creating the video happen together, or not at all.
  hostedGenerate: (manifestId: string, body: { expectedManifestHash: string; consentDigest: string }) =>
    request<JobSummary>(`/api/manifests/${manifestId}/hosted-generate`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  hostedTakes: (shotId: string) => request<ShotHostedVideoTakesSummary>(`/api/shots/${shotId}/hosted-takes`),
  h3Diagnostics: (shotId: string, manifestId: string) => request<H3PacketDiagnosticsSummary>(`/api/shots/${shotId}/video-manifests/${manifestId}/h3-diagnostics`),
  // P02: an actor's performance. Reading writes nothing; save and undo each write one revision.
  scenePerformance: (sceneId: string, instanceId: string) =>
    request<ScenePerformanceSummary>(`/api/scenes/${sceneId}/instances/${instanceId}/performance`),
  saveScenePerformance: (sceneId: string, instanceId: string, body: { expectedSceneVersion: number; expectedRevision: number; idempotencyKey: string; payload: ScenePerformancePayloadV1 }) =>
    request<ScenePerformanceSummary>(`/api/scenes/${sceneId}/instances/${instanceId}/performance`, { method: 'PUT', body: JSON.stringify(body) }),
  undoScenePerformance: (sceneId: string, instanceId: string, body: { expectedSceneVersion: number; expectedRevision: number; idempotencyKey: string }) =>
    request<ScenePerformanceSummary>(`/api/scenes/${sceneId}/instances/${instanceId}/performance/undo`, { method: 'POST', body: JSON.stringify(body) }),
  // P05 · proposals. Staging writes no revision; apply and reject are the artist's, from the panel.
  performanceProposals: (sceneId: string, instanceId: string) =>
    request<ScenePerformanceProposalSummary[]>(`/api/scenes/${sceneId}/instances/${instanceId}/performance/proposals`),
  stagePerformanceProposal: (sceneId: string, instanceId: string, body: {
    expectedSceneVersion: number; expectedRevision: number; observedStateToken: string; rangeStart: number; rangeEnd: number
    rationale: string; idempotencyKey: string; payload: ScenePerformancePayloadV1; observedTime?: number
  }) => request<ScenePerformanceProposalSummary>(`/api/scenes/${sceneId}/instances/${instanceId}/performance/proposals`, { method: 'POST', body: JSON.stringify(body) }),
  applyPerformanceProposal: (proposalId: string) =>
    request<ScenePerformanceProposalSummary>(`/api/performance-proposals/${proposalId}/apply`, { method: 'POST' }),
  rejectPerformanceProposal: (proposalId: string) =>
    request<ScenePerformanceProposalSummary>(`/api/performance-proposals/${proposalId}/reject`, { method: 'POST' }),
  // P04: motion candidates. The browser sends IDs and numbers; the server builds the compiler requests.
  motionLibrary: () => request<MotionLibraryOverview>('/api/motion-library'),
  checkMotionPlan: (sceneId: string, instanceId: string, body: { libraryId: string; contactId: string; spans: MotionPlanSpanRequest[]; assemble: boolean }) =>
    request<MotionPlanVerdict>(`/api/scenes/${sceneId}/instances/${instanceId}/motion-plan/check`, { method: 'POST', body: JSON.stringify(body) }),
  motionCandidates: (sceneId: string, instanceId: string) =>
    request<MotionCandidateSummary[]>(`/api/scenes/${sceneId}/instances/${instanceId}/motion-candidates`),
  createMotionCandidate: (sceneId: string, instanceId: string, body: {
    expectedSceneVersion: number; expectedPerformanceRevision: number; contactId: string; libraryId: string
    spans: MotionPlanSpanRequest[]; idempotencyKey: string; correctionOf?: string | null; adjustCm?: number[] | null; driftToleranceMm?: number | null
  }) => request<MotionCandidateSummary>(`/api/scenes/${sceneId}/instances/${instanceId}/motion-candidates`, { method: 'POST', body: JSON.stringify(body) }),
  decideMotionCandidate: (attemptId: string, body: { decision: 'Approved' | 'Rejected'; note: string }) =>
    request<MotionCandidateSummary>(`/api/motion-candidates/${attemptId}/decision`, { method: 'POST', body: JSON.stringify(body) }),
  useMotionCandidate: (attemptId: string, body: { expectedSceneVersion: number; expectedPerformanceRevision: number; idempotencyKey: string }) =>
    request<UsedMotionCandidateSummary>(`/api/motion-candidates/${attemptId}/use`, { method: 'POST', body: JSON.stringify(body) }),
  // G02 · an approved candidate as a game-engine motion package. Reading describes the compiler once; exporting freezes one package.
  motionPackages: (attemptId: string) => request<MotionPackageExportsSummary>(`/api/motion-candidates/${attemptId}/motion-packages`),
  exportMotionPackage: (attemptId: string, body: { clipName: string; eventKinds: Record<string, string>; idempotencyKey: string }) =>
    request<MotionPackageSummary>(`/api/motion-candidates/${attemptId}/motion-packages`, { method: 'POST', body: JSON.stringify(body) }),
  motionPackage: (exportId: string) => request<MotionPackageSummary>(`/api/motion-packages/${exportId}`),
  motionPackageDownloadUrl: (exportId: string) => `/api/motion-packages/${exportId}/download`,
  videoChoice: (shotId: string) => request<{ choice?: ShotVideoChoiceSummary | null }>(`/api/shots/${shotId}/video-choice`),
  // Saves which take the video follows and where it would be made; nothing is prepared or sent.
  saveVideoChoice: (shotId: string, body: { expectedRevision: number; renderJobId: string; contentHash: string; fromFrame: number; toFrame: number; destinationId: string }) =>
    request<{ choice?: ShotVideoChoiceSummary | null }>(`/api/shots/${shotId}/video-choice`, { method: 'PUT', body: JSON.stringify({ ...body, mode: 'FollowPerformance' }) }),
  // Freezes a manifest only; dispatchManifest is what starts the engine.
  renderFromBlockout: (bindingId: string, body: { expectedShotVersion: number; adapterId: string; startCandidateId?: string }) =>
    request<GenerationManifestSummary>(`/api/scene-stills/${bindingId}/render-from-blockout`, { method: 'POST', body: JSON.stringify(body) }),
  renderSceneStill: async (sceneId: string, body: { shotId: string; expectedSceneVersion: number; expectedShotVersion: number; camera: SceneCameraSummary; startTime: number; endTime: number; stillTime: number; file: Blob }) => {
    const bytes = await body.file.arrayBuffer()
    if (bytes.byteLength === 0) throw new Error('The scene renderer produced an empty image. Try rendering the frame again.')
    const form = new FormData()
    form.append('file', new Blob([bytes], { type: body.file.type || 'image/png' }), 'scene-still.png')
    form.append('shotId', body.shotId)
    form.append('expectedSceneVersion', String(body.expectedSceneVersion))
    form.append('expectedShotVersion', String(body.expectedShotVersion))
    form.append('camera', JSON.stringify(body.camera))
    form.append('startTime', String(body.startTime))
    form.append('endTime', String(body.endTime))
    form.append('stillTime', String(body.stillTime))
    const response = await fetch(`/api/scenes/${sceneId}/shot-stills`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
    if (!response.ok) {
      const text = await response.text()
      let problem: { error?: string; title?: string } | undefined
      try { problem = JSON.parse(text) as { error?: string; title?: string } } catch { /* Preserve plain service error text. */ }
      throw new ApiError(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`, response.status)
    }
    return response.json() as Promise<SceneShotBindingSummary>
  },
  prepareSceneRender: (sceneId: string, bindingId: string) =>
    request<SceneRenderSummary>(`/api/scenes/${sceneId}/shot-renders`, { method: 'POST', body: JSON.stringify({ bindingId }) }),
  sceneRender: (jobId: string) => request<SceneRenderSummary>(`/api/scene-renders/${jobId}`),
  uploadSceneRenderFrame: async (jobId: string, frameIndex: number, frame: Blob) => {
    const bytes = await frame.arrayBuffer()
    if (bytes.byteLength === 0) throw new Error(`The scene renderer produced an empty frame at index ${frameIndex}.`)
    const form = new FormData()
    form.append('file', new Blob([bytes], { type: 'image/png' }), `frame-${String(frameIndex).padStart(6, '0')}.png`)
    const response = await fetch(`/api/scene-renders/${jobId}/frames/${frameIndex}`, {
      method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form,
    })
    if (!response.ok) {
      const text = await response.text()
      let problem: { error?: string; title?: string } | undefined
      try { problem = JSON.parse(text) as { error?: string; title?: string } } catch { /* Preserve plain service error text. */ }
      throw new ApiError(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`, response.status)
    }
    return response.json() as Promise<SceneRenderFrameReceipt>
  },
  completeSceneRender: (jobId: string) =>
    request<SceneRenderSummary>(`/api/scene-renders/${jobId}/complete`, { method: 'POST' }),
  sceneMotionSample: (sceneId: string, instanceId: string, time: number) =>
    request<SceneMotionSampleSummary>(`/api/scenes/${sceneId}/instances/${instanceId}/motion-sample?time=${time}`),
  sceneMotionEvaluation: (sceneId: string, time: number) =>
    request<SceneMotionEvaluationSummary>(`/api/scenes/${sceneId}/motion-evaluation?time=${time}`),
  sceneAnnotations: (sceneId: string) => request<SceneAnnotationSummary[]>(`/api/scenes/${sceneId}/annotations`),
  addSceneAnnotation: (sceneId: string, body: { instanceId: string; anchor: number[]; camera: SceneCameraSummary; body: string }) =>
    request<SceneAnnotationSummary>(`/api/scenes/${sceneId}/annotations`, { method: 'POST', body: JSON.stringify(body) }),
  resolveSceneAnnotation: (annotationId: string) => request<SceneAnnotationSummary>(`/api/scene-annotations/${annotationId}/resolve`, { method: 'POST' }),
  sceneProposals: (sceneId: string) => request<SceneProposalSummary[]>(`/api/scenes/${sceneId}/proposals`),
  acceptSceneProposal: (proposalId: string) => request<SceneProposalSummary>(`/api/scene-proposals/${proposalId}/accept`, { method: 'POST' }),
  rejectSceneProposal: (proposalId: string) => request<SceneProposalSummary>(`/api/scene-proposals/${proposalId}/reject`, { method: 'POST' }),
  applySceneProposal: (proposalId: string) => request<SceneProposalSummary>(`/api/scene-proposals/${proposalId}/apply`, { method: 'POST' }),
  webMcpSceneContext: (sceneId: string, instanceId: string | undefined, referenceAssetId: string | undefined, directorMode: boolean, time: number, signal?: AbortSignal) =>
    request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/director/scene-context?sceneId=${sceneId}${instanceId ? `&instanceId=${instanceId}` : ''}${referenceAssetId ? `&referenceAssetId=${referenceAssetId}` : ''}&directorMode=${directorMode}&time=${encodeURIComponent(String(time))}`, { signal }),
  sceneBlockouts: (referenceAssetId?: string) =>
    request<SceneBlockoutPlanSummary[]>(`/api/scene-blockouts${referenceAssetId ? `?referenceAssetId=${referenceAssetId}` : ''}`),
  sceneBlockoutForScene: (sceneId: string) => request<SceneBlockoutPlanSummary>(`/api/scenes/${sceneId}/blockout`),
  rejectSceneBlockout: (planId: string) => request<SceneBlockoutPlanSummary>(`/api/scene-blockouts/${planId}/reject`, { method: 'POST' }),
  applySceneBlockout: (planId: string, sceneName?: string) =>
    request<SceneSummary>(`/api/scene-blockouts/${planId}/apply`, { method: 'POST', body: JSON.stringify({ sceneName: sceneName ?? null }) }),
  webMcpProposeSceneBlockout: (body: Record<string, unknown>, signal?: AbortSignal) =>
    request<WebMcpEnvelope<SceneBlockoutPlanSummary>>('/api/webmcp/scene-blockouts', { method: 'POST', body: JSON.stringify(body), signal }),
  webMcpProposeSceneEdit: (body: Record<string, unknown>, signal?: AbortSignal) =>
    request<WebMcpEnvelope<SceneProposalSummary>>('/api/webmcp/scene-proposals', { method: 'POST', body: JSON.stringify(body), signal }),
  webMcpPerformanceContext: (sceneId: string, instanceId: string, rangeStart: number, rangeEnd: number, time: number, signal?: AbortSignal) =>
    request<WebMcpEnvelope<Record<string, unknown>>>(`/api/webmcp/director/performance-context?sceneId=${sceneId}&instanceId=${instanceId}&rangeStart=${rangeStart}&rangeEnd=${rangeEnd}&time=${encodeURIComponent(String(time))}`, { signal }),
  webMcpProposePerformanceChange: (body: Record<string, unknown>, signal?: AbortSignal) =>
    request<WebMcpEnvelope<ScenePerformanceProposalSummary>>('/api/webmcp/performance-proposals', { method: 'POST', body: JSON.stringify(body), signal }),
  prepareManifest: (shotId: string, body: { expectedShotVersion: number; expectedSketchRevision: number; route: GenerationRoute; purpose: GenerationPurpose; compositionAssetId?: string; creativeBriefOverride?: string; markupRevision?: number; allowSketchCompositionFallback?: boolean; videoEndpointRole?: 'LastFrame'; videoEndpointSourceCandidateId?: string }) => request<GenerationManifestSummary>(`/api/shots/${shotId}/manifests/prepare`, { method: 'POST', body: JSON.stringify(body) }),
  generateDraft: (shotId: string, expectedShotVersion: number, adapterId = 'comfyui-fast-draft', options?: { compositionAssetId?: string; creativeBriefOverride?: string; markupRevision?: number; allowSketchCompositionFallback?: boolean }) => request<JobSummary>(`/api/shots/${shotId}/generate-draft`, { method: 'POST', body: JSON.stringify({ expectedShotVersion, adapterId, ...options }) }),
  prepareVideoManifest: (shotId: string, body: { expectedShotVersion: number; motionBrief: string; firstFrameCandidateId?: string; lastFrameCandidateId?: string; confirmEndpointCompatibility: boolean; quality: 'Low' | 'Medium' | 'High'; takeId: string }) => request<GenerationManifestSummary>(`/api/shots/${shotId}/video-manifests/prepare`, { method: 'POST', body: JSON.stringify(body) }),
  promoteVideoTake: (shotId: string, jobId: string, expectedShotVersion: number, adapterId = 'comfyui-h3-video') => request<JobSummary>(`/api/shots/${shotId}/video-jobs/${jobId}/promote`, { method: 'POST', body: JSON.stringify({ expectedShotVersion, adapterId }) }),
  manifests: (shotId: string) => request<GenerationManifestSummary[]>(`/api/shots/${shotId}/manifests`),
  uploadImage: async (file: Blob, fileName: string) => {
    // WebKit can drop a nonempty image when it serializes a Blob in FormData.
    // Send the materialized bytes directly for picked files and canvas exports.
    const bytes = await file.arrayBuffer()
    if (bytes.byteLength === 0) throw new Error('The browser produced an empty image. Try exporting the guide again.')
    const query = new URLSearchParams({ fileName })
    const response = await fetch('/api/assets/images?' + query, {
      method: 'POST', headers: { 'X-Storyboard-Studio': '1', 'Content-Type': 'application/octet-stream' }, body: bytes,
    })
    if (!response.ok) {
      const text = await response.text()
      let problem: { error?: string; title?: string } | undefined
      try { problem = JSON.parse(text) as { error?: string; title?: string } } catch { /* Preserve plain provider error text. */ }
      throw new Error(problem?.error || problem?.title || text || `${response.status} ${response.statusText}`)
    }
    return response.json() as Promise<AssetSummary>
  },
  assets: (includeArchived = false) => request<AssetSummary[]>(`/api/assets${includeArchived ? '?includeArchived=true' : ''}`),
  generateAssetImage: (body: { name: string; creativeBrief: string; route: GenerationRoute; adapterId: string; compositionAssetId?: string; referenceAssetIds: string[]; revisionFamilyId?: string; parentAssetId?: string; useCurrentFrame?: boolean; authorityTarget?: { referenceId: string; expectedVersion: number; description: string; lockedConstraint: string } }) => request<JobSummary>('/api/assets/generate-image', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  assetRevisions: (assetId: string) => request<AssetSummary[]>(`/api/assets/${assetId}/revisions`),
  cutoutReadiness: (assetId: string) => request<ImageCutoutReadiness>(`/api/assets/${assetId}/cutout-readiness`),
  /** The explicit click: queues one cut out of this picture through ComfyUI. */
  cutOut: (assetId: string) => request<JobSummary>(`/api/assets/${assetId}/cutout`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' } }),
  // Prepares a frozen new-angle packet on the target shot; nothing is sent until dispatch.
  newAngle: (shotId: string, body: { expectedShotVersion: number; sourceAssetId: string; rotate: number; tilt: NewAngleTilt; zoom: NewAngleZoom }) =>
    request<GenerationManifestSummary>(`/api/shots/${shotId}/new-angle`, { method: 'POST', body: JSON.stringify(body) }),
  addAssetRevision: (parentAssetId: string, assetId: string, prompt = 'Imported revision', engine = 'Imported') => request<AssetSummary>(`/api/assets/${parentAssetId}/revisions`, { method: 'POST', body: JSON.stringify({ assetId, prompt, engine }) }),
  makeAssetRevisionCurrent: (assetId: string) => request<AssetSummary>(`/api/assets/${assetId}/make-current`, { method: 'POST' }),
  /** Link an asset to the image it was made from, or clear the link with null. */
  setAssetReference: (assetId: string, referenceAssetId: string | null) => request<AssetSummary>(`/api/assets/${assetId}/reference`, { method: 'PUT', body: JSON.stringify({ referenceAssetId }) }),
  updateAsset: (assetId: string, body: { displayName: string; collectionId?: string; tags: string[]; notes: string }) => request<AssetSummary>(`/api/assets/${assetId}`, { method: 'PUT', body: JSON.stringify(body) }),
  archiveAsset: (assetId: string) => request<AssetSummary>(`/api/assets/${assetId}/archive`, { method: 'POST' }),
  restoreAsset: (assetId: string) => request<AssetSummary>(`/api/assets/${assetId}/restore`, { method: 'POST' }),
  assetCollections: () => request<AssetCollectionSummary[]>('/api/asset-collections'),
  createAssetCollection: (body: { name: string; color: string }) => request<AssetCollectionSummary>('/api/asset-collections', { method: 'POST', body: JSON.stringify(body) }),
  updateAssetCollection: (id: string, body: { name: string; color: string }) => request<AssetCollectionSummary>(`/api/asset-collections/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  deleteAssetCollection: (id: string) => request<void>(`/api/asset-collections/${id}`, { method: 'DELETE' }),
  assetUsage: () => request<AssetUsageSummary[]>('/api/assets/usage'),
  assetPosters: () => request<string[]>('/api/assets/posters'),
  sfxReview: () => request<SfxReviewBoard>('/api/sfx-review'),
  setSfxReviewSources: (body: { listPath: string; takeRoots: string[]; exportPath: string }) => request<SfxReviewBoard>('/api/sfx-review/sources', { method: 'PUT', headers: { 'X-Storyboard-Studio': '1' }, body: JSON.stringify(body) }),
  /** Accept one take of a sound, reject it with an optional note, or return it to Pending. */
  decideSfx: (name: string, decision: AssetReviewDecision, note?: string, takeSha256?: string) => request<SfxSoundSummary>(`/api/sfx-review/sounds/${encodeURIComponent(name)}/decision`, { method: 'POST', body: JSON.stringify({ decision, note, takeSha256 }) }),
  exportSfx: () => request<SfxExportResult>('/api/sfx-review/export', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' } }),
  assetPlacements: (filters?: { assetId?: string; shotId?: string }) => { const params = new URLSearchParams(); if (filters?.assetId) params.set('assetId', filters.assetId); if (filters?.shotId) params.set('shotId', filters.shotId); return request<AssetPlacementSummary[]>(`/api/asset-placements${params.size ? `?${params}` : ''}`) },
  placeAsset: (assetId: string, shotId: string, role: string) => request<AssetPlacementSummary>(`/api/assets/${assetId}/placements`, { method: 'POST', body: JSON.stringify({ shotId, role }) }),
  removeAssetPlacement: (id: string) => request<void>(`/api/asset-placements/${id}`, { method: 'DELETE' }),
  library: () => request<LibraryAuthoritySummary[]>('/api/library'),
  libraryVersions: (libraryId: string) => request<LibraryAuthorityVersionSummary[]>(`/api/library/${libraryId}/versions`),
  importLibraryAuthority: (libraryId: string) => request<ReferenceSummary>(`/api/library/${libraryId}/import`, { method: 'POST' }),
  deleteLibraryAuthority: (libraryId: string) => request<void>(`/api/library/${libraryId}`, { method: 'DELETE' }),
  promoteToLibrary: (referenceId: string) => request<LibraryAuthoritySummary>(`/api/references/${referenceId}/promote-to-library`, { method: 'POST' }),
  pullLibraryUpdate: (referenceId: string) => request<ReferenceSummary>(`/api/references/${referenceId}/pull-library-update`, { method: 'POST' }),
  createReference: (body: { name: string; category: string; description: string; lockedConstraint: string; accent: string; imageAssetId?: string }) => request<ReferenceSummary>('/api/references', { method: 'POST', body: JSON.stringify(body) }),
  referenceVersions: (referenceId: string) => request<ReferenceVersionSummary[]>(`/api/references/${referenceId}/versions`),
  createReferenceVersion: (referenceId: string, body: { expectedVersion: number; description: string; lockedConstraint: string; imageAssetId?: string }) => request<ReferenceSummary>(`/api/references/${referenceId}/versions`, { method: 'POST', body: JSON.stringify(body) }),
  updateReference: (referenceId: string, body: { name: string; category: string; accent: string }) => request<ReferenceSummary>(`/api/references/${referenceId}`, { method: 'PUT', body: JSON.stringify(body) }),
  deleteReference: (referenceId: string) => request<void>(`/api/references/${referenceId}`, { method: 'DELETE' }),
  promoteReferenceVersion: (referenceId: string, version: number) => request<ReferenceSummary>(`/api/references/${referenceId}/versions/${version}/promote`, { method: 'POST' }),
  deleteReferenceVersion: (referenceId: string, version: number) => request<ReferenceSummary>(`/api/references/${referenceId}/versions/${version}`, { method: 'DELETE' }),
  createShot: (body: { code: string; title: string; description: string; durationFrames: number; camera: string; action: string; referenceIds: string[]; constraints: string[]; initialImageAssetId?: string }) => request<ShotSummary>('/api/shots', { method: 'POST', body: JSON.stringify(body) }),
  deleteShot: (shotId: string, acceptRatifiedLoss = false) => request<{ code: string; candidates: number; ratifiedVersions: number; comments: number; jobs: number }>(`/api/shots/${shotId}?acceptRatifiedLoss=${acceptRatifiedLoss}`, { method: 'DELETE' }),
  duplicateShot: (shotId: string) => request<ShotSummary>(`/api/shots/${shotId}/duplicate`, { method: 'POST' }),
  updateShot: (shotId: string, body: { expectedUpdatedAt: string; title: string; description: string; durationFrames: number; camera: string; action: string; referenceIds: string[]; constraints: string[] }) => request<ShotSummary>(`/api/shots/${shotId}`, { method: 'PUT', body: JSON.stringify(body) }),
  generationAdapters: () => request<GenerationAdapterSummary[]>('/api/generation/adapters'),
  job: (jobId: string) => request<JobSummary>(`/api/jobs/${jobId}`),
  retryJob: (jobId: string) => request<JobSummary>(`/api/jobs/${jobId}/retry`, { method: 'POST' }),
  acknowledgeJob: (jobId: string) => request<void>(`/api/jobs/${jobId}/acknowledge`, { method: 'POST' }),
  backupStatus: () => request<BackupStatus>('/api/maintenance/status'),
  runtimeStatus: () => request<RuntimeReadinessSummary>('/api/runtime/status'),
  productionExportStatus: () => request<ProductionExportReadiness>('/api/export/production/status'),
  draftWorkflow: (shotId: string, useSketch?: boolean, useCurrentFrame?: boolean) => {
    const query = new URLSearchParams()
    if (useSketch !== undefined) query.set('useSketch', String(useSketch))
    if (useCurrentFrame !== undefined) query.set('useCurrentFrame', String(useCurrentFrame))
    const queryString = query.toString()
    return request<DraftWorkflowSummary>(`/api/shots/${shotId}/draft-workflow${queryString ? `?${queryString}` : ''}`)
  },
  dispatchManifest: (manifestId: string, expectedManifestHash: string, adapterId: string) => request<JobSummary>(`/api/manifests/${manifestId}/dispatch`, { method: 'POST', body: JSON.stringify({ expectedManifestHash, adapterId }) }),
  generationPreflight: (manifestId: string, adapterId: string) => request<GenerationPreflightSummary>(`/api/manifests/${manifestId}/preflight?adapterId=${encodeURIComponent(adapterId)}`),
  candidates: (shotId: string) => request<CandidateVersionSummary[]>(`/api/shots/${shotId}/candidates`),
  updateVideoEndpoints: (shotId: string, body: { expectedUpdatedAt: string; firstFrameCandidateId?: string; lastFrameCandidateId?: string }) => request<ShotSummary>(`/api/shots/${shotId}/video-endpoints`, { method: 'PUT', body: JSON.stringify(body) }),
  filmExportStatus: () => request<FilmExportStatus>('/api/export/film/status'),
  renderFilm: (body: FilmExportRequest) => request<JobSummary>('/api/export/film', { method: 'POST', body: JSON.stringify(body) }),
  createCameraMoveEndpoints: (shotId: string, body: { expectedUpdatedAt: string; sourceCandidateId: string; move: CameraMove; amount: number; startAssetId?: string; endAssetId?: string }) => request<ShotSummary>(`/api/shots/${shotId}/video-endpoints/camera-move`, { method: 'POST', body: JSON.stringify(body) }),
}
