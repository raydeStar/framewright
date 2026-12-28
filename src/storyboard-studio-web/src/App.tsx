import { lazy, Suspense, useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { flushSync } from 'react-dom'
import { Aperture, ArrowLeft, AudioLines, ArrowRight, BadgeCheck, Bot, Boxes, Check, ChevronDown, CircleAlert, CircleDot, CircleSlash, Clapperboard, Plus, Film, GalleryHorizontalEnd, Globe2, Grid2X2, Library, LoaderCircle, LockKeyhole, MessageCircle, PersonStanding, RefreshCw, Search, Settings, Sparkles, WandSparkles, X } from 'lucide-react'
import { ApiError, studioApi } from './api'
import { approvalWords } from './approvalWords'
import { drawingDraft } from './drawingFiles'
import { getSupersededJobIds } from './jobState'
import Dialog from './components/Dialog'
import { AuthorityEditorDialog, ShotEditorDialog } from './components/ManageDialogs'
import AssetWorkspace from './components/AssetWorkspace'
import BoardLibrary from './components/BoardLibrary'
import Toolbox, { BoardShortcuts } from './components/Toolbox'
import { matchesTool, studioTools, type OpenTool, type PictureTool, type InspectorTool } from './studioTools'
import AuthorityWorkspace from './components/AuthorityWorkspace'
import ProjectSwitcher from './components/ProjectSwitcher'
import SampleWelcome from './components/SampleWelcome'
import SetupDrawer from './components/SetupDrawer'
import ErrorBoundary from './components/ErrorBoundary'
import { SampleArtContext } from './sampleArt'
import AuthorityLibraryDialog from './components/AuthorityLibraryDialog'
import WorldWorkspace from './components/WorldWorkspace'
const SceneWorkspace = lazy(() => import('./components/SceneWorkspace'))
const AnimateWorkspace = lazy(() => import('./components/AnimateWorkspace'))
// Sound review only loads when someone opens it.
const SfxReviewWorkspace = lazy(() => import('./components/SfxReviewWorkspace'))
import { BoardWorkspace, MusicLibraryDialog, ReviewWorkspace, SequenceWorkspace, ShotWorkspace } from './components/StudioWorkspaces'
import { FRAMEWRIGHT_WEBMCP_TOOL_NAMES, registerFramewrightWebMcp } from './webmcp'
import { DEFAULT_ASSET_ROUTE, formatAssetRoute, formatWorkspaceRoute, parseRoute, showRoute } from './routes'
import type { AgentActivityEntry, AssetGenerationDraft, AssetSummary, CodexAssistResponse, DirectorAssetView, DirectorSceneView, DirectorViewQuery, IntegrationSummary, JobSummary, PairingStatusSummary, ReferenceSummary, ShotRevisionProposalSummary, ShotSummary, StudioSnapshot, Workspace } from './types'

const SketchWorkspace = lazy(() => import('./components/SketchWorkspace'))

const workspaceItems: { id: Workspace; label: string; hint: string; icon: React.ReactNode }[] = [
  { id: 'board', label: 'Board', hint: 'Every shot and reference at a glance', icon: <Grid2X2 /> },
  { id: 'assets', label: 'Assets', hint: 'Images, 3D models, audio and video', icon: <Library /> },
  { id: 'sounds', label: 'Sounds', hint: 'Listen, compose music and review sound effects', icon: <AudioLines /> },
  { id: 'world', label: 'World', hint: 'The look and rules every picture follows', icon: <Globe2 /> },
  { id: 'animate', label: 'Animate', hint: 'Rig a character, test how it bends and make it move', icon: <PersonStanding /> },
  { id: 'scene', label: 'Scene', hint: '3D staging, cameras and blockouts', icon: <Boxes /> },
  { id: 'shot', label: 'Shot', hint: 'One shot: its picture, notes and details', icon: <Aperture /> },
  { id: 'review', label: 'Review', hint: 'Compare versions and check a shot', icon: <GalleryHorizontalEnd /> },
  { id: 'sequence', label: 'Sequence', hint: 'Play, add sound and export the film', icon: <Clapperboard /> },
]

export default function App() {
  const [studio, setStudio] = useState<StudioSnapshot | null>(null)
  // The address says where the page was, so a refresh comes back to it.
  const [openedAt] = useState(() => parseRoute(window.location.pathname, window.location.search))
  const [workspace, setWorkspace] = useState<Workspace>(openedAt.workspace)
  // The scene a shot's still came from, when the artist asks to open it.
  const [sceneToOpen, setSceneToOpen] = useState<string>()
  const [boardView, setBoardView] = useState<'shots' | 'authorities'>('shots')
  const [musicDialog, setMusicDialog] = useState(() => new URLSearchParams(window.location.search).get('music') === 'local')
  const [creatingProject, setCreatingProject] = useState(false)
  const [selectedId, setSelectedId] = useState(openedAt.shotId ?? '')
  const [reviewCandidateId, setReviewCandidateId] = useState<string>()
  const [tool, setTool] = useState<'select' | 'draw' | 'comment'>('select')
  const [setupOpen, setSetupOpen] = useState(() => new URLSearchParams(window.location.search).get('setup') === '1')
  const [assistantOpen, setAssistantOpen] = useState(false)
  const [commandOpen, setCommandOpen] = useState(false)
  const [toolbox, setToolbox] = useState<'all' | 'updates' | PictureTool>()
  const [libraryLaunch, setLibraryLaunch] = useState<{ token: string; create: boolean; target?: InspectorTool; source?: string }>()
  const [sequenceTool, setSequenceTool] = useState<'voice' | 'music' | 'export'>()
  const [videoLaunch, setVideoLaunch] = useState<{ shot: string; asset: string }>()
  const [integrations, setIntegrations] = useState<IntegrationSummary[]>([])
  const [integrationBusy, setIntegrationBusy] = useState(false)
  const [codexBusy, setCodexBusy] = useState(false)
  const [codexResult, setCodexResult] = useState<CodexAssistResponse | null>(null)
  const [codexImplementation, setCodexImplementation] = useState<{ id: number; direction: string }>()
  const [assetGenerationDraft, setAssetGenerationDraft] = useState<AssetGenerationDraft>()
  const [assetLandingId, setAssetLandingId] = useState<string>()
  const [authorityGeneration, setAuthorityGeneration] = useState<{ authorityId: string; expectedVersion: number; description: string; lockedConstraint: string }>()
  const [selectedAuthorityId, setSelectedAuthorityId] = useState<string | undefined>(openedAt.authorityId)
  // The character open in Rig & Animate, which its address names.
  const [characterId, setCharacterId] = useState<string | undefined>(openedAt.characterId)
  const [directorMode, setDirectorMode] = useState(false)
  const [displayedRevision, setDisplayedRevision] = useState<{ shotId: string; version: number; archived: boolean }>()
  const [commentPin, setCommentPin] = useState<{ x: number; y: number } | null>(null)
  const [commentText, setCommentText] = useState('')
  const [commentReference, setCommentReference] = useState<ReferenceSummary>()
  const [dismissedJobs, setDismissedJobs] = useState<string[]>([])
  const observedJobStates = useRef<Map<string, JobSummary['state']> | undefined>(undefined)
  const [toast, setToast] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [actionBusy, setActionBusy] = useState(false)
  const [entityEditor, setEntityEditor] = useState<{ kind: 'shot'; shot?: ShotSummary; initialImage?: File; videoSource?: AssetSummary } | { kind: 'authority'; authority?: ReferenceSummary } | null>(null)
  const [pairing, setPairing] = useState<PairingStatusSummary>()
  const [needsPairing, setNeedsPairing] = useState(false)
  const [libraryOpen, setLibraryOpen] = useState(false)
  const [agentOpen, setAgentOpen] = useState(false)
  const [agentToolsEnabled, setAgentToolsEnabled] = useState(true)
  const [webMcpAvailable, setWebMcpAvailable] = useState(false)
  const [webMcpDetail, setWebMcpDetail] = useState('Checking browser support…')
  const [agentActivity, setAgentActivity] = useState<AgentActivityEntry[]>([])
  const [proposalLoadError, setProposalLoadError] = useState<string>()
  const [agentProposals, setAgentProposals] = useState<ShotRevisionProposalSummary[]>([])
  const selectedShotRef = useRef<{ id?: string; version?: number }>({})
  const directorViewRef = useRef<DirectorViewQuery | undefined>(undefined)
  // What the Scene workspace has open, so browser tools can describe the
  // selected object rather than the last shot the artist looked at.
  const sceneViewRef = useRef<DirectorSceneView | undefined>(undefined)
  const assetViewRef = useRef<DirectorAssetView | undefined>(undefined)
  const noteAssetView = useCallback((view: DirectorAssetView | undefined) => { assetViewRef.current = view }, [])
  const workspaceRef = useRef<Workspace>('shot')
  const [sceneProposalSignal, setSceneProposalSignal] = useState(0)
  const [performanceProposalSignal, setPerformanceProposalSignal] = useState(0)
  const [sceneBlockoutSignal, setSceneBlockoutSignal] = useState(0)
  const activitySequence = useRef(0)
  const proposalLoadSequence = useRef(0)
  const loadAgentProposalsRef = useRef<(() => Promise<void>) | undefined>(undefined)

  const refresh = useCallback(async (quiet = false) => {
    try {
      const next = await studioApi.snapshot(); setStudio(current => sameSnapshot(current, next) ? current : next); setSelectedId(current => current || next.shots[0]?.id || ''); if (!quiet) setError(null)
    } catch (e) { if (e instanceof ApiError && e.status === 401) setNeedsPairing(true); else if (!quiet) setError(e instanceof Error ? e.message : 'Could not load the studio.') }
  }, [])
  const acceptQueuedJob = useCallback((job: JobSummary) => {
    // The enqueue response is the first durable proof that work exists. Put it
    // into shared state now so JobsDock and the global poller follow it even if
    // the originating dialog closes before the next snapshot refresh.
    setStudio(current => current ? {
      ...current,
      jobs: [job, ...current.jobs.filter(existing => existing.id !== job.id)],
    } : current)
    setDismissedJobs(current => current.filter(id => id !== job.id))
  }, [])
  const followGeneration = useCallback(async (shotId: string, startingVersion: number) => {
    for (let attempt = 0; attempt < 80; attempt++) {
      await new Promise(resolve => window.setTimeout(resolve, 250))
      try {
        const next = await studioApi.snapshot(); setStudio(next)
        const shot = next.shots.find(item => item.id === shotId); const related = next.jobs.find(job => job.shotId === shotId)
        if ((shot && shot.version > startingVersion) || related?.state === 'Failed' || related?.state === 'Cancelled') return
      } catch { /* The ordinary refresh path owns the visible connection error. */ }
    }
  }, [])

  useEffect(() => { void refresh() }, [refresh])
  useEffect(() => {
    const running = studio?.jobs.some(x => x.state === 'Queued' || x.state === 'Running')
    if (!running) return
    const timer = window.setInterval(() => void refresh(true), 700)
    return () => window.clearInterval(timer)
  }, [studio?.jobs, refresh])
  useEffect(() => {
    if (!studio) return
    if (!observedJobStates.current) {
      observedJobStates.current = new Map(studio.jobs.map(job => [job.id, job.state]))
      return
    }
    for (const job of studio.jobs) {
      const previous = observedJobStates.current.get(job.id)
      if ((previous === 'Queued' || previous === 'Running') && job.state === 'Completed') {
        if (job.error) setError(`${job.shotCode}: ${job.error}`)
        else setToast(job.workType === 'Asset' ? `${job.shotCode} is ready in Assets.` : `${job.shotCode} ${job.kind.toLowerCase()} is ready to review.`)
        if (job.workType === 'Asset' && job.outputAssetId) setAssetLandingId(job.outputAssetId)
      }
      if ((previous === 'Queued' || previous === 'Running') && job.state === 'Failed') setError(`${job.shotCode}: ${job.error ?? 'Generation failed.'}`)
      observedJobStates.current.set(job.id, job.state)
    }
  }, [studio])
  // A timer clears only the toast it was started for. A message that arrived
  // as the previous one expired was otherwise erased by the old timer before
  // its own effect could cancel it, and never appeared at all.
  useEffect(() => { if (!toast) return; const shown = toast; const timer = window.setTimeout(() => setToast(current => current === shown ? null : current), 3200); return () => window.clearTimeout(timer) }, [toast])
  useEffect(() => {
    const keydown = (event: KeyboardEvent) => {
      if (document.querySelector('dialog[open]')) return
      const typing = event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k') { event.preventDefault(); setCommandOpen(true); return }
      if (event.key === '/' && !typing) { event.preventDefault(); setCommandOpen(true); return }
      // Modal dialogs handle their own Escape via the native `cancel` event, so
      // only the non-modal assistant panel is dismissed here. Handling Escape
      // for all of them would close two layers on a single press.
      if (event.key === 'Escape' && assistantOpen) { setAssistantOpen(false); return }
      // Director Mode hides the rails, so Escape must lead back out — but only
      // once the modal on top of it has had its own press.
      if (event.key === 'Escape' && directorMode && !document.querySelector('dialog[open]')) setDirectorMode(false)
    }
    window.addEventListener('keydown', keydown)
    return () => window.removeEventListener('keydown', keydown)
  }, [assistantOpen, directorMode])
  // Full view belongs to the visual surface currently being directed. Leaving
  // the workspace exits it, so the shell never stays hidden on another surface.
  useEffect(() => {
    setDirectorMode(false)
    if (workspace !== 'assets') { setLibraryLaunch(undefined); setAssetLandingId(undefined) }
    if (workspace !== 'assets' && workspace !== 'authority') setAssetGenerationDraft(undefined)
    if (workspace !== 'authority') setAuthorityGeneration(undefined)
    if (workspace !== 'sequence') setSequenceTool(undefined)
    if (workspace !== 'shot') setVideoLaunch(undefined)
  }, [workspace])
  // Every workspace but the asset library writes its own address here; the
  // library writes its view, filter and open asset itself. Moving to another
  // workspace, shot or reference adds a step that Back returns from.
  useEffect(() => {
    if (!studio || workspace === 'assets' || musicDialog) return
    showRoute(formatWorkspaceRoute(workspace, selectedId || undefined, selectedAuthorityId, characterId))
  }, [characterId, selectedAuthorityId, selectedId, studio, workspace, musicDialog])
  // Back and Forward change the address first; the studio follows it. This is
  // the same move as choosing that workspace from the rail, so it leaves
  // unsaved edits exactly as the rail would. The library reads its own view,
  // filter and open asset from the address when it opens.
  useEffect(() => {
    const follow = () => {
      const route = parseRoute(window.location.pathname, window.location.search)
      if (route.shotId) setSelectedId(route.shotId)
      if (route.authorityId) setSelectedAuthorityId(route.authorityId)
      if (route.workspace === 'animate') setCharacterId(route.characterId)
      // What was open over the last place stays behind with it: a drawing, a
      // library launch, the music window unless this address names one. A
      // finished job points the library at its result for the next visit, but
      // the entry being returned to names its own place, so that wins.
      setAssetGenerationDraft(undefined)
      setAuthorityGeneration(undefined)
      setLibraryLaunch(undefined)
      setAssetLandingId(undefined)
      setMusicDialog(new URLSearchParams(window.location.search).get('music') === 'local')
      setWorkspace(route.workspace)
    }
    window.addEventListener('popstate', follow)
    return () => window.removeEventListener('popstate', follow)
  }, [])

  const selected = studio?.shots.find(x => x.id === selectedId) ?? studio?.shots[0]
  selectedShotRef.current = { id: selected?.id, version: selected?.version }
  // Browser tools must describe the revision on screen, which is the archived
  // candidate whenever one is being previewed rather than the live head.
  const previewing = displayedRevision && displayedRevision.shotId === selected?.id && workspace === 'shot' ? displayedRevision : undefined
  workspaceRef.current = workspace
  directorViewRef.current = selected ? {
    kind: 'shot',
    shotId: selected.id,
    displayedVersion: previewing?.version ?? selected.version,
    archived: previewing?.archived ?? false,
    directorMode: directorMode && workspace === 'shot',
    tool,
  } : undefined
  const selectedAuthority = studio?.references.find(x => x.id === selectedAuthorityId)
  const comments = useMemo(() => studio?.comments.filter(x => x.shotId === selected?.id && x.version === selected.version && x.state === 'Open') ?? [], [studio, selected])
  const references = useMemo(() => studio?.references.filter(x => selected?.referenceIds.includes(x.id)) ?? [], [studio, selected])
  const webMcpReady = studio !== null
  const noteDisplayedRevision = useCallback((revision: { shotId: string; version: number; archived: boolean }) => setDisplayedRevision(current =>
    current && current.shotId === revision.shotId && current.version === revision.version && current.archived === revision.archived ? current : revision), [])
  // Applying is a validated server operation, not a UI shortcut: it refuses a
  // stale or undecided proposal, records the one moment it was applied, and
  // hands back frozen instructions for the ordinary revision surface. Nothing
  // here authorizes a provider; the artist's Generate action still does that.
  const applyProposal = useCallback(async (proposal: ShotRevisionProposalSummary) => {
    const result = await studioApi.webMcpApplyProposal(proposal.id)
    void loadAgentProposalsRef.current?.()
    if (!result.ok || !result.data) return result.message
    const instructions = result.data.instructions
    const preserved = instructions.preservedConstraints.length > 0
      ? `\n\nPRESERVE EXACTLY: ${instructions.preservedConstraints.join('; ')}.`
      : ''
    const targeted = instructions.targetedNotes.length > 0
      ? `\n\nTARGETED NOTES:\n${instructions.targetedNotes.map(note => `- at ${Math.round(note.x * 100)}% across / ${Math.round(note.y * 100)}% down: ${note.body}`).join('\n')}`
      : ''
    setSelectedId(instructions.shotId)
    setCodexImplementation({ id: Date.now(), direction: `${instructions.direction}${preserved}${targeted}` })
    setWorkspace('shot')
    setAgentOpen(false)
    setToast(`${instructions.code} direction applied. Nothing has been generated yet.`)
    return undefined
  }, [])
  const loadAgentProposals = useCallback(async () => {
    const sequence = ++proposalLoadSequence.current
    try {
      const result = await studioApi.webMcpProposals()
      if (sequence !== proposalLoadSequence.current) return
      if (result.ok && result.data) {
        setAgentProposals(result.data)
        setProposalLoadError(undefined)
      } else {
        setProposalLoadError(result.message || 'Could not refresh revision proposals.')
      }
    } catch {
      if (sequence === proposalLoadSequence.current) setProposalLoadError('Could not refresh revision proposals. Try Refresh again.')
    }
  }, [])
  loadAgentProposalsRef.current = loadAgentProposals
  useEffect(() => {
    if (!webMcpReady) return
    if (!agentToolsEnabled) {
      setWebMcpAvailable(false)
      setWebMcpDetail('Browser tools are paused for this tab. Your storyboard remains fully usable.')
      return
    }
    const unregister = registerFramewrightWebMcp({
      getSelectedShotId: () => selectedShotRef.current.id,
      getSelectedShotVersion: () => selectedShotRef.current.version,
      // The Scene workspace publishes what it has open through a ref, which does
      // not re-render this shell, so the packet is assembled when a tool asks
      // rather than when the shell last rendered. Otherwise an agent would be
      // told about the selection before last.
      getDirectorView: () => {
        const scene = sceneViewRef.current
        if (workspaceRef.current === 'scene') return scene
        if (workspaceRef.current === 'assets') return assetViewRef.current
        return workspaceRef.current === 'shot' ? directorViewRef.current : undefined
      },
      // A scene proposal is acted on in the scene inspector, so do not open the
      // agent panel over the very controls the artist needs. The activity log
      // still records the call.
      onSceneProposal: () => setSceneProposalSignal(value => value + 1),
      // A performance proposal is reviewed in the actor's Performance panel, for the same reason.
      onPerformanceProposal: () => setPerformanceProposalSignal(value => value + 1),
      // A blockout plan is reviewed in the same inspector, for the same reason.
      onSceneBlockout: () => setSceneBlockoutSignal(value => value + 1),
      onAvailability: (available, detail) => { setWebMcpAvailable(available); setWebMcpDetail(detail) },
      onActivity: (toolName, state, message) => setAgentActivity(current => [{ id: ++activitySequence.current, tool: toolName, state, message, at: new Date().toISOString() }, ...current].slice(0, 12)),
      // An external tool may read context immediately after this call returns.
      // Commit navigation first, so that read describes the visible workspace.
      onInspectShot: (shotId, continuity) => flushSync(() => { setSelectedId(shotId); setWorkspace(continuity ? 'review' : 'shot'); setAgentOpen(true) }),
      onProposal: proposal => { setAgentOpen(true); if (proposal) setAgentProposals(current => [proposal, ...current.filter(item => item.id !== proposal.id)]); else void loadAgentProposals() },
      onJobStatus: () => { setAgentOpen(true); void refresh(true) },
    })
    void loadAgentProposals()
    return unregister
  }, [webMcpReady, agentToolsEnabled, loadAgentProposals, refresh])

  const inspectIntegrations = async () => {
    setIntegrationBusy(true); setError(null)
    try { setIntegrations(await studioApi.integrations()) } catch (e) { setError(e instanceof Error ? e.message : 'Integration discovery failed.') }
    finally { setIntegrationBusy(false) }
  }
  const inspectPairing = async () => { try { setPairing(await studioApi.pairingStatus()) } catch { /* Setup can still show provider status. */ } }
  useEffect(() => { if (setupOpen && integrations.length === 0) void inspectIntegrations() }, [integrations.length, setupOpen])
  useEffect(() => { if (setupOpen) void inspectPairing() }, [setupOpen])

  const ratify = async () => {
    if (!selected || actionBusy) return
    setActionBusy(true)
    try { await studioApi.ratify(selected.id, selected.version); setToast(`${selected.code} v${selected.version} is approved.`); await refresh() }
    catch (e) { setError(e instanceof Error ? e.message : 'Could not approve this version.') }
    finally { setActionBusy(false) }
  }
  const addComment = async () => {
    if (!selected || !commentPin || !commentText.trim()) return
    try {
      const reference = commentReference
      await studioApi.comment(selected.id, { ...commentPin, body: commentText, referenceId: reference?.id })
      setCommentPin(null); setCommentText(''); setCommentReference(undefined); setTool('select')
      setToast(reference ? `${reference.name} v${reference.version} pinned to this frame.` : 'Feedback pinned to this exact version.')
      await refresh()
    }
    catch (e) { setError(e instanceof Error ? e.message : 'Could not save the comment.') }
  }
  const resolveComment = async (commentId: string) => {
    try { await studioApi.resolveComment(commentId); setToast('Feedback resolved.'); await refresh() }
    catch (e) { setError(e instanceof Error ? e.message : 'Could not resolve the comment.') }
  }
  const moveComment = async (commentId: string, x: number, y: number) => {
    try {
      const moved = await studioApi.moveComment(commentId, x, y)
      setStudio(current => current ? { ...current, comments: current.comments.map(comment => comment.id === moved.id ? moved : comment) } : current)
    } catch (e) { setError(e instanceof Error ? e.message : 'Could not move the feedback pin.') }
  }
  const askCodex = async (mode = 'Directing pass', message = 'Review this shot for camera language, continuity, pacing, and a clean first/last frame strategy.') => {
    if (!selected) return
    setCodexBusy(true); setAssistantOpen(true); setCodexResult(null)
    try { setCodexResult(await studioApi.codex(mode, message, selected.id)) }
    catch (e) { setError(e instanceof Error ? e.message : 'Codex assistance failed.') }
    finally { setCodexBusy(false) }
  }

  if (!studio && needsPairing) return <PairingGate onPaired={() => { setNeedsPairing(false); void refresh() }} />
  if (!studio && error) return <main className="load-failure"><div className="studio-mark"><Film /><span>F</span></div><p className="eyebrow">Local service unavailable</p><h1>Framewright could not open</h1><p>{error}</p><button className="primary" onClick={() => void refresh()}><RefreshCw size={17} />Try again</button></main>
  // Only an absent snapshot means "still loading". A snapshot with no shots is a
  // real, loaded, empty project — treating it as loading left it on the
  // skeleton forever, with no way to reach the empty state that explains it.
  if (!studio) return <StudioSkeleton />

  const activeShotJob = selected && studio.jobs.find(job => job.shotId === selected.id && (job.state === 'Queued' || job.state === 'Running'))
  const generationBusy = actionBusy || Boolean(activeShotJob)
  // Board, Assets, and World are project-level workspaces; the others need a shot.
  const active: Workspace = selected || workspace === 'assets' || workspace === 'sounds' || workspace === 'world' || workspace === 'animate' || workspace === 'scene' || (workspace === 'authority' && selectedAuthority) ? workspace : 'board'
  const openAsset = (asset: AssetSummary) => {
    if (asset.projectId !== studio.project.id || asset.isArchived) return
    const view = ({ Image: 'images', Video: 'video', Model: 'models', Audio: 'audio' } as const)[asset.kind]
    setCommandOpen(false)
    setDirectorMode(false)
    setAssetGenerationDraft(undefined)
    setAssetLandingId(undefined)
    setLibraryLaunch({ token: crypto.randomUUID(), create: false })
    showRoute(formatAssetRoute({ ...DEFAULT_ASSET_ROUTE, view, assetId: asset.id }))
    setWorkspace('assets')
  }
  const openTool: OpenTool = (id, picture) => {
    setCommandOpen(false)
    if (studioTools.some(tool => tool.id === id && 'source' in tool) && !picture) {
      setToolbox(id as PictureTool)
      return
    }
    setToolbox(undefined)
    if (picture && (picture.projectId !== studio.project.id || picture.kind !== 'Image' || picture.isArchived)) {
      setError('Choose an available image in this project.')
      return
    }
    if (id === 'video' || id === 'shot') { setEntityEditor({ kind: 'shot', videoSource: picture }); return }
    if (id === 'setup') { setSetupOpen(true); void inspectIntegrations(); return }
    if (id === 'reference') { setEntityEditor({ kind: 'authority' }); return }
    if (id === 'music' && !selected) { setMusicDialog(true); return }
    if (id === 'voice' || id === 'export' || id === 'music') {
      if (!selected) { setToast('Add a shot before opening the sequence.'); return }
      setSequenceTool(id)
      setWorkspace('sequence')
      return
    }
    if (id === 'scene' || id === 'world' || id === 'sounds') { setWorkspace(id); return }

    // A launch is a one-time instruction. Subsequent visits follow the URL again.
    setAssetLandingId(undefined)
    setDirectorMode(false)
    const view = id === 'audio' || id === 'models' ? id : id === 'videoLibrary' ? 'video' : id === 'quick' ? 'all' : 'images'
    showRoute(formatAssetRoute({ ...DEFAULT_ASSET_ROUTE, view, assetId: picture?.id, reviewing: id === 'quick' }))
    setLibraryLaunch({ token: crypto.randomUUID(), create: id === 'image',
      target: id === 'model' || id === 'cut' || id === 'angle' ? id : undefined, source: picture?.id })
    if (id === 'draw' || id === 'over') {
      setAssetGenerationDraft(drawingDraft(studio.project.id, { from: picture }))
    } else setAssetGenerationDraft(undefined)
    setWorkspace('assets')
  }
  const shotScoped = active === 'shot' || active === 'review' || active === 'sequence'

  return <SampleArtContext.Provider value={Boolean(studio.project.isSample)}><div className={`app-shell${directorMode && (active === 'shot' || active === 'scene' || (active === 'assets' && !assetGenerationDraft)) ? ' director-mode' : ''}`}>
    <a className="skip-link" href="#studio-workspace">Skip to workspace</a>
    <aside className="workspace-rail" aria-label="Workspaces">
      <button className="brand" onClick={() => setWorkspace('board')} aria-label="Framewright home" title="Framewright · Build every shot with intention"><div className="brand-glyph"><Film size={20} /></div><span>FRAME</span></button>
      <nav aria-label="Production workspaces">{workspaceItems.map(item => <button key={item.id} aria-current={active === item.id ? 'page' : undefined} disabled={!selected && !['board', 'assets', 'sounds', 'world', 'animate', 'scene'].includes(item.id)} title={!selected && !['board', 'assets', 'sounds', 'world', 'animate', 'scene'].includes(item.id) ? 'Add a shot to this sequence first.' : item.hint} className={active === item.id ? 'active' : ''} onClick={() => {
          if (item.id === 'assets') { setAssetGenerationDraft(undefined); setLibraryLaunch(undefined); setAssetLandingId(undefined) }
          setWorkspace(item.id)
        }}>{item.icon}<span>{item.label}</span></button>)}</nav>
      <div className="rail-bottom"><button className="rail-tools" onClick={() => setToolbox('updates')} title="New tools and recent updates" aria-label="New tools and updates"><Sparkles /><span>New tools</span></button></div>
    </aside>
    <section className={`app-main workspace-${active}`}>
      <header className="context-bar">
        <div className="project-lead">{active !== 'board' && <button className="project-back" onClick={() => setWorkspace('board')} aria-label="Return to shot board" title="Return to shot board"><ArrowLeft size={17} /></button>}<ProjectSwitcher project={studio.project} creating={creatingProject} onCreatingChange={setCreatingProject} onError={setError} onSwitched={message => {
          // Switching replaces every entity on screen, so shot-scoped state is
          // dropped rather than carried into a project that does not contain it.
          setSelectedId(''); setSelectedAuthorityId(undefined); setCharacterId(undefined); setReviewCandidateId(undefined)
          setLibraryLaunch(undefined); setVideoLaunch(undefined); setSequenceTool(undefined); setMusicDialog(false); setToolbox(undefined)
          setAssetGenerationDraft(undefined); setAssetLandingId(undefined); setAuthorityGeneration(undefined)
          setCommentPin(null); setCommentReference(undefined); setCodexResult(null)
          setWorkspace('board'); setBoardView('shots')
          setToast(message); void refresh()
        }} /></div>
        <div className="context-center"><span>{studio.project.sequenceCode}</span><i />{shotScoped && selected && <><span>{selected.code}</span><i /></>}{active === 'authority' && selectedAuthority && <><span>{selectedAuthority.name}</span><i /></>}<strong>{active === 'authority' ? 'Reference' : workspaceItems.find(x => x.id === active)?.label}</strong></div>
        <div className="context-actions"><button className="search-button studio-find" onClick={() => setCommandOpen(true)} aria-label="Search studio"><Search size={16} /><span>Search studio</span><kbd>Ctrl K</kbd></button><button className="agent-button" data-testid="agent-activity-button" title="Optional: suggestions from a connected AI agent" onClick={() => { setAgentOpen(true); void loadAgentProposals() }}><Bot size={15} />Agent{webMcpAvailable && <i className="online-dot" title="An agent can connect" />}</button><button className="connection-button" title="Image generation, connections and storage" onClick={() => { setSetupOpen(true); void inspectIntegrations() }}><Settings size={15} />Settings</button><button className="primary studio-create" onClick={() => setToolbox('all')} aria-label="Create and explore" title="Create and explore"><Plus size={17} />Create</button></div>
      </header>

      <div id="studio-workspace" className="workspace-host" tabIndex={-1}>
        <ErrorBoundary key={active} onLeave={active === 'board' ? undefined : () => setWorkspace('board')}>
        {active === 'board' && <BoardWorkspace shortcuts={<>
          <BoardShortcuts onTool={openTool} onMore={() => setToolbox('all')} />
          {!studio.shots.length && <BoardLibrary key={studio.project.id} projectId={studio.project.id} open={openAsset} onTool={openTool} />}
        </>} studio={studio} selectedId={selected?.id ?? ''} initialView={boardView} banner={studio.project.isSample ? <SampleWelcome key={studio.project.id} projectId={studio.project.id} onStartProject={() => setCreatingProject(true)} /> : undefined} onViewChange={setBoardView} onSelect={setSelectedId} onOpen={id => { setSelectedId(id); setWorkspace('shot') }} onCreateShot={initialImage => setEntityEditor({ kind: 'shot', initialImage })} onCreateAuthority={() => setEntityEditor({ kind: 'authority' })} onEditAuthority={authority => { setBoardView('authorities'); setSelectedAuthorityId(authority.id); setWorkspace('authority') }} onOpenLibrary={() => setLibraryOpen(true)} onOpenWorld={() => setWorkspace('world')} onChanged={message => { if (message) setToast(message); void refresh() }} />}
        {active === 'assets' && !assetGenerationDraft && <AssetWorkspace key={libraryLaunch?.token ?? studio.project.id} launch={libraryLaunch} onTool={openTool} directorMode={directorMode} onDirectorMode={setDirectorMode} onDirectorView={noteAssetView} studio={studio} initialAssetId={assetLandingId} onEditAuthority={authority => { setSelectedAuthorityId(authority.id); setWorkspace('authority') }} onOpenGeneration={draft => { setDirectorMode(false); setLibraryLaunch(undefined); setAssetLandingId(undefined); setAssetGenerationDraft(draft) }} onOpenSequence={() => setWorkspace('sequence')} onJobQueued={acceptQueuedJob} onToast={setToast} />}
        {active === 'assets' && assetGenerationDraft && <Suspense fallback={<WorkspaceLoading label="Opening image workspace" />}><SketchWorkspace key={assetGenerationDraft.id} shot={selected ?? assetFallbackShot(assetGenerationDraft)} references={studio.references} assetDraft={assetGenerationDraft} onSwitchDrawing={setAssetGenerationDraft} onPictureSaved={id => {
          setAssetGenerationDraft(undefined)
          setLibraryLaunch(undefined)
          setAssetLandingId(id)
          showRoute(formatAssetRoute({ ...DEFAULT_ASSET_ROUTE, view: 'images', assetId: id }))
          setToast('Drawing saved in Images. Your editable draft stays in the drawing pad.')
        }} onOpenFrame={() => setAssetGenerationDraft(undefined)} onJobQueued={() => undefined} onAssetJobQueued={job => { acceptQueuedJob(job); setAssetGenerationDraft(undefined); setToast(`${job.shotCode} queued. You can keep working while Framewright renders it.`) }} /></Suspense>}
        {active === 'sounds' && <Suspense fallback={<WorkspaceLoading label="Opening sound review" />}><SfxReviewWorkspace onCompose={() => setMusicDialog(true)} onLibrary={() => openTool('audio')} key={studio.project.id} onToast={setToast} /></Suspense>}
        {active === 'animate' && <Suspense fallback={<WorkspaceLoading label="Opening Rig & Animate" />}><AnimateWorkspace key={studio.project.id} characterId={characterId} onCharacter={setCharacterId} onToast={setToast} /></Suspense>}
        {active === 'scene' && <Suspense fallback={<WorkspaceLoading label="Opening scenes" />}><SceneWorkspace onTool={openTool} studio={studio} onToast={setToast} proposalSignal={sceneProposalSignal} performanceProposalSignal={performanceProposalSignal} blockoutSignal={sceneBlockoutSignal} directorMode={directorMode} onDirectorMode={setDirectorMode} onDirectorView={view => { sceneViewRef.current = view }} onShotRendered={shotId => { setSelectedId(shotId); setWorkspace('review'); void refresh() }} onTakeRendered={shotId => { setSelectedId(shotId); setWorkspace('shot'); void refresh() }} initialSceneId={sceneToOpen} /></Suspense>}
        {active === 'world' && <WorldWorkspace project={studio.project} onSaved={(saved, message) => { setStudio(current => current ? { ...current, project: saved } : current); setToast(message) }} />}
        {active === 'authority' && selectedAuthority && !assetGenerationDraft && <AuthorityWorkspace studio={studio} authority={selectedAuthority} onBack={() => { setBoardView('authorities'); setWorkspace('board') }} onOpenGeneration={(draft, revision) => { setAuthorityGeneration({ authorityId: selectedAuthority.id, expectedVersion: selectedAuthority.version, ...revision }); setAssetGenerationDraft(draft) }} onJobQueued={acceptQueuedJob} onChanged={(saved, message) => { setSelectedAuthorityId(saved.id); setToast(message); void refresh() }} onDeleted={message => { setSelectedAuthorityId(undefined); setBoardView('authorities'); setWorkspace('board'); setToast(message); void refresh() }} />}
        {active === 'authority' && selectedAuthority && assetGenerationDraft && authorityGeneration && <Suspense fallback={<WorkspaceLoading label="Opening reference workspace" />}><SketchWorkspace key={assetGenerationDraft.id} shot={selected ?? assetFallbackShot(assetGenerationDraft)} references={studio.references} assetDraft={assetGenerationDraft} authorityTarget={{ referenceId: authorityGeneration.authorityId, expectedVersion: authorityGeneration.expectedVersion, description: authorityGeneration.description, lockedConstraint: authorityGeneration.lockedConstraint }} onOpenFrame={() => { setAssetGenerationDraft(undefined); setAuthorityGeneration(undefined) }} onJobQueued={() => undefined} onAssetJobQueued={job => { acceptQueuedJob(job); setAssetGenerationDraft(undefined); setAuthorityGeneration(undefined); setToast(`${job.shotCode} queued. Its new reference version will attach automatically when ready.`) }} /></Suspense>}
        {active === 'shot' && selected && <ShotWorkspace videoLaunch={videoLaunch} onVideoConsumed={() => setVideoLaunch(undefined)} studio={studio} shot={selected} comments={comments} references={references} tool={tool} setTool={setTool} directorMode={directorMode} onDirectorMode={setDirectorMode} onOpenSetup={() => { setSetupOpen(true); void inspectIntegrations() }} setupRevision={integrations} onDisplayedRevision={noteDisplayedRevision} onAddComment={(x, y, reference) => { setCommentPin({ x, y }); setCommentReference(reference); setCommentText(reference ? `Use this approved reference for the subject or region marked here.` : '') }} onMoveComment={moveComment} onResolveReferencePin={resolveComment} onRatify={ratify} onOpenReview={candidateId => { setReviewCandidateId(candidateId); setWorkspace('review') }} onOpenAssets={() => setWorkspace('assets')} onOpenScene={sceneId => { setSceneToOpen(sceneId); setWorkspace('scene') }} onEdit={() => setEntityEditor({ kind: 'shot', shot: selected })} onShotSaved={saved => { setStudio(current => current ? { ...current, shots: current.shots.map(item => item.id === saved.id ? saved : item) } : current); setToast(`${saved.code} description saved${saved.version !== selected.version ? ` as working v${saved.version}` : ''}.`); void refresh(true) }} onShotContractSaved={(saved, message) => { setStudio(current => current ? { ...current, shots: current.shots.map(item => item.id === saved.id ? saved : item) } : current); setToast(message); void refresh(true) }} onCandidatesChanged={async message => { setToast(message); await refresh() }} onJobQueued={() => { setToast('Generation started. It will keep running if you leave this shot.'); void followGeneration(selected.id, selected.version) }} onAskCodex={() => void askCodex()} codexBusy={codexBusy} generationBusy={generationBusy} activeJob={activeShotJob} implementationRequest={codexImplementation} onImplementationConsumed={() => setCodexImplementation(undefined)} onSketchLaunchConsumed={() => undefined} />}
        {active === 'review' && selected && <ReviewWorkspace studio={studio} shot={selected} comments={comments} initialCandidateId={reviewCandidateId} onReturnToShot={() => setWorkspace('shot')} onResolveComment={id => void resolveComment(id)} onCandidatesChanged={async message => { setToast(message); await refresh() }} generationBusy={generationBusy} />}
        {active === 'sequence' && selected && <SequenceWorkspace musicOpen={musicDialog} setMusicOpen={setMusicDialog} launch={sequenceTool} onConsumed={() => setSequenceTool(undefined)} studio={studio} selectedId={selected.id} onSelect={setSelectedId} onReordered={() => void refresh()} onJobQueued={acceptQueuedJob} />}
        </ErrorBoundary>
      </div>

      <JobsDock jobs={studio.jobs} scopeShotId={active === 'board' ? undefined : shotScoped ? selected?.id : null} frameShotId={active === 'shot' ? selected?.id : undefined} onOpen={() => void refresh()} onRetry={async job => { try { const retry = await studioApi.retryJob(job.id); setToast(`${retry.shotCode} retry ${retry.attempt} queued.`); setDismissedJobs(current => current.filter(id => id !== job.id)); if (retry.workType === 'Shot') void followGeneration(retry.shotId, studio.shots.find(shot => shot.id === retry.shotId)?.version ?? 0); await refresh(true) } catch (reason) { setError(reason instanceof Error ? reason.message : 'Could not retry this generation.') } }} dismissed={dismissedJobs} onDismiss={id => { setDismissedJobs(current => [...current, id]); void studioApi.acknowledgeJob(id).then(() => refresh(true)).catch(() => undefined) }} />
    </section>

    {musicDialog && active !== 'sequence' && <MusicLibraryDialog key={studio.project.id} jobs={studio.jobs} framesPerSecond={studio.project.framesPerSecond}
      onClose={() => setMusicDialog(false)} onPlaced={() => void refresh()} onJobQueued={acceptQueuedJob} />}
    {setupOpen && <SetupDrawer project={studio.project} integrations={integrations} pairing={pairing} busy={integrationBusy} onProjectSaved={() => void refresh()} onRefresh={() => { void inspectIntegrations(); void inspectPairing() }} onRotatePairing={async () => setPairing(await studioApi.rotatePairing())} onRevokePairing={async () => setPairing(await studioApi.revokePairing())} onClose={() => setSetupOpen(false)} onAskCodex={() => { setSetupOpen(false); void askCodex('Integration setup', 'Inspect the configured integration status shown by Framewright and recommend the next safe setup steps. Do not change files or submit jobs.') }} />}
    {assistantOpen && selected && <AssistantDrawer shotCode={selected.code} busy={codexBusy} result={codexResult} onClose={() => setAssistantOpen(false)} onAsk={(message) => void askCodex('Directing pass', message)} onImplement={direction => { setCodexImplementation({ id: Date.now(), direction }); setAssistantOpen(false); setWorkspace('shot') }} />}
    {commentPin && selected && <CommentComposer code={selected.code} reference={commentReference} text={commentText} setText={setCommentText} onSave={() => void addComment()} onClose={() => { setCommentPin(null); setCommentReference(undefined); setTool('select') }} />}
    {toolbox && <Toolbox key={studio.project.id} projectId={studio.project.id} hasShots={Boolean(selected)} start={toolbox} onClose={() => setToolbox(undefined)} onTool={openTool} />}
    {commandOpen && <CommandPalette studio={studio} onTool={openTool} onAsset={openAsset} onClose={() => setCommandOpen(false)} onWorkspace={next => { setWorkspace(next); setCommandOpen(false) }} onShot={id => { setSelectedId(id); setWorkspace('shot'); setCommandOpen(false) }} />}
    {entityEditor?.kind === 'shot' && <ShotEditorDialog shot={entityEditor.shot} initialImage={entityEditor.initialImage} videoSource={entityEditor.videoSource} references={studio.references} suggestedCode={nextShotCode(studio.shots)} framesPerSecond={studio.project.framesPerSecond} onClose={() => setEntityEditor(null)} onSaved={saved => {
      if (entityEditor.videoSource && saved.currentAssetId === entityEditor.videoSource.id) {
        setVideoLaunch({ shot: saved.id, asset: entityEditor.videoSource.id })
      }
      setEntityEditor(null)
      // Bind the new shot immediately, without briefly displaying the previous one.
      if (!entityEditor.shot) setStudio(prev => prev && !prev.shots.some(s => s.id === saved.id) ? { ...prev, shots: [...prev.shots, saved] } : prev)
      setSelectedId(saved.id); setWorkspace('shot'); setToast(`${saved.code} ${saved.currentAssetId ? 'added with its picture' : 'added to the board'}.`); void refresh() }} />}
    {entityEditor?.kind === 'authority' && <AuthorityEditorDialog onClose={() => setEntityEditor(null)} onSaved={saved => { setEntityEditor(null); setBoardView('authorities'); setSelectedAuthorityId(saved.id); setWorkspace('authority'); setToast(`${saved.name} v${saved.version} created as reference.`); void refresh() }} />}
    {libraryOpen && <AuthorityLibraryDialog onClose={() => setLibraryOpen(false)} onError={setError} onChanged={message => { setToast(message); void refresh() }} />}
    {agentOpen && <AgentActivityPanel available={webMcpAvailable} enabled={agentToolsEnabled} detail={webMcpDetail} activity={agentActivity} proposals={agentProposals} loadError={proposalLoadError} shots={studio.shots} onToggleEnabled={() => setAgentToolsEnabled(value => !value)} onClose={() => setAgentOpen(false)} onRefresh={() => void loadAgentProposals()} onUpdated={() => void loadAgentProposals()} onApply={applyProposal} />}
    {toast && <div className="toast success" role="status" aria-live="polite"><Check size={17} />{toast}</div>}
    {error && <div className="toast error" role="alert"><CircleAlert size={17} /><span>{error}</span><button onClick={() => setError(null)} aria-label="Dismiss error"><X size={16} /></button></div>}
  </div></SampleArtContext.Provider>
}

// While a job runs the shell polls every 700 ms. Most polls return exactly what
// is on screen; keeping the same object then means nothing re-renders.
function sameSnapshot(current: StudioSnapshot | null, next: StudioSnapshot) {
  return current !== null && JSON.stringify(current) === JSON.stringify(next)
}

function nextShotCode(shots: ShotSummary[]) {
  const next = Math.max(0, ...shots.map(shot => Number.parseInt(shot.code.match(/\d+/)?.[0] ?? '0', 10))) + 10
  return `SH-${String(next).padStart(3, '0')}`
}

function WorkspaceLoading({ label }: { label: string }) {
  return <main className="workspace workspace-loading" role="status"><LoaderCircle className="spin" /><p>{label}</p></main>
}

// Asset generation shares the composition workspace without pretending the
// result belongs to a shot. The fallback only supplies layout metadata to the
// shared editor when a project does not have any shots yet.
function assetFallbackShot(draft: AssetGenerationDraft): ShotSummary {
  return {
    id: draft.id,
    code: 'ASSET',
    title: draft.name,
    description: draft.initialPrompt,
    stage: 'Sketch',
    approval: 'Working',
    version: 1,
    durationFrames: 0,
    sortOrder: 0,
    visualVariant: 0,
    openComments: 0,
    continuityState: 'Not applicable',
    camera: 'Asset composition',
    action: '',
    referenceIds: [],
    constraints: [],
    updatedAt: new Date(0).toISOString(),
  }
}

/**
 * Shown while the first snapshot loads. Replaces a centred spinner: the shell
 * chrome is static and can be drawn immediately, so drawing it makes the app
 * feel like it is opening rather than stalling, and stops the whole layout
 * shifting into place when data lands.
 */
function StudioSkeleton() {
  return <div className="app-shell is-skeleton" role="status" aria-live="polite" data-testid="studio-skeleton">
    <span className="sr-only">Opening the studio</span>
    <aside className="workspace-rail" aria-hidden="true">
      <div className="brand"><div className="brand-glyph"><Film size={20} /></div><span>FRAME</span></div>
      <nav>{workspaceItems.map(item => <div key={item.id} className="skeleton-rail-item">{item.icon}<span>{item.label}</span></div>)}</nav>
    </aside>
    <section className="app-main">
      <header className="context-bar"><div className="project-identity"><div><span className="skeleton-line w-60" /><span className="skeleton-line w-120" /></div></div><div /><div /></header>
      <div className="workspace-host">
        <main className="workspace board-workspace" aria-hidden="true">
          <section className="board-heading"><div><span className="skeleton-line w-120" /><span className="skeleton-line w-260 tall" /></div></section>
          <section className="shot-wall">{Array.from({ length: 6 }, (_, index) => <div key={index} className="skeleton-card"><div className="skeleton-thumb" /><div className="skeleton-card-body"><span className="skeleton-line w-140" /><span className="skeleton-line w-full" /><span className="skeleton-line w-80" /></div></div>)}</section>
        </main>
      </div>
    </section>
  </div>
}

function JobsDock({ jobs, scopeShotId, frameShotId, onOpen, onRetry, dismissed, onDismiss }: { jobs: StudioSnapshot['jobs']; scopeShotId?: string | null; frameShotId?: string; onOpen: () => void; onRetry: (job: JobSummary) => Promise<void>; dismissed: string[]; onDismiss: (id: string) => void }) {
  const [retrying, setRetrying] = useState(false)
  const [open, setOpen] = useState(false)
  const underway = jobs.filter(x => x.state === 'Queued' || x.state === 'Running')
  const active = underway.find(x => x.state === 'Running') ?? underway[0]
  // Everything that finished recently, so a job that completed while the
  // artist was elsewhere is still there to be found rather than gone.
  const settled = jobs
    .filter(job => (job.state === 'Completed' || job.state === 'Failed' || job.state === 'Cancelled')
      && !dismissed.includes(job.id)
      && Date.now() - new Date(job.completedAt ?? job.createdAt).getTime() < 30 * 60 * 1000)
    .sort((a, b) => (b.completedAt ?? b.createdAt).localeCompare(a.completedAt ?? a.createdAt))
    .slice(0, 8)

  if (active) return <div className="jobs-queue" data-testid="jobs-queue">
    <button className={`jobs-dock active${active.warning ? ' has-warning' : ''}`} onClick={() => setOpen(value => !value)} data-testid="jobs-dock"
      aria-expanded={open}
      aria-label={`${underway.length} job${underway.length === 1 ? '' : 's'} underway. ${active.shotCode} ${active.kind}: ${active.warning ? 'needs attention, ' : ''}${active.phase}, ${active.progress}%`}>
      {active.warning ? <CircleAlert size={15} /> : <LoaderCircle className="spin" size={15} />}<span><strong>{active.shotCode} · {active.kind}</strong><small>{active.phase}{underway.length > 1 ? ` · ${underway.length - 1} waiting safely` : ''}</small></span><div className="job-progress" role="progressbar" aria-label="Generation progress" aria-valuemin={0} aria-valuemax={100} aria-valuenow={active.progress}><i style={{ width: `${active.progress}%` }} /></div><em>{active.progress}%</em><ChevronDown size={14} />
    </button>
    {/* A render that stopped moving says so where the artist is already
        looking, with what to do; the job itself keeps waiting. On the job's
        own shot the frame already carries the explanation, and repeating it
        here would cover the controls beneath the dock. */}
    {active.warning && active.shotId !== frameShotId && <p className="jobs-dock-warning" role="status" data-testid="jobs-dock-warning"><CircleAlert size={14} /><span>{active.warning}</span></p>}
    {open && <div className="jobs-queue-panel" data-testid="jobs-queue-panel" role="group" aria-label="Work queue">
      <header>
        <strong>Work queue</strong>
        <button type="button" onClick={onOpen} aria-label="Refresh the work queue">Refresh</button>
      </header>
      <ul>
        {underway.map(job => <li key={job.id} data-testid="jobs-queue-item" data-state={job.state}>
          <span><strong>{job.shotCode}</strong><small>{job.kind} · {job.phase}</small></span>
          <div className="job-progress" role="progressbar" aria-label={`${job.shotCode} progress`}
            aria-valuemin={0} aria-valuemax={100} aria-valuenow={job.progress}>
            <i style={{ width: `${job.progress}%` }} /></div>
          <em>{job.state === 'Queued' ? 'waiting' : `${job.progress}%`}</em>
        </li>)}
        {settled.map(job => <li key={job.id} data-testid="jobs-queue-item" data-state={job.state}>
          <span><strong>{job.shotCode}</strong><small>{job.kind} · {job.state === 'Completed' ? job.phase : job.error || job.state}</small></span>
          {job.state === 'Failed' && job.error?.includes('Open-frame check:') && <span>
            <a href={'/api/jobs/'+job.id+'/frame-overlay/dense'} target="_blank" rel="noreferrer">Dense overlay</a>
            {' · '}<a href={'/api/jobs/'+job.id+'/frame-overlay/game'} target="_blank" rel="noreferrer">Game overlay</a>
          </span>}
          {job.state === 'Completed' && job.outputAssetId
            ? <em className="job-done">delivered</em>
            : <button type="button" disabled={retrying}
                onClick={() => { setRetrying(true); void onRetry(job).finally(() => setRetrying(false)) }}>Retry</button>}
        </li>)}
      </ul>
      <p>Work continues if you leave this screen. Progress comes from the renderer itself, step by step where ComfyUI reports steps, never from a timer.</p>
    </div>}
  </div>

  // Terminal failures used to be invisible: this dock only ever rendered
  // Queued and Running, so a job that failed simply vanished and the artist was
  // left waiting for a render that was never coming. §18 of the handoff names
  // Blocked and Failed as first-class job states — this is where they surface.
  const superseded = getSupersededJobIds(jobs)
  const stalled = jobs
    .filter(job => (job.state === 'Failed' || job.state === 'Cancelled') && !superseded.has(job.id)
      && !dismissed.includes(job.id) && !job.acknowledgedAt
      && (scopeShotId === null ? job.workType !== 'Shot' : !scopeShotId || job.shotId === scopeShotId))
    .sort((a, b) => (b.completedAt ?? b.createdAt).localeCompare(a.completedAt ?? a.createdAt))[0]
  if (!stalled) return null
  const failed = stalled.state === 'Failed'
  return <div className={`jobs-dock stalled ${failed ? 'is-failed' : 'is-cancelled'}`} role="alert" data-testid="jobs-dock-stalled">
    {failed ? <CircleAlert size={15} /> : <CircleSlash size={15} />}
    <span>
      <strong>{stalled.shotCode} · {stalled.kind} {failed ? 'failed' : 'cancelled'}</strong>
      <small title={stalled.error}>{stalled.error || (failed ? 'The renderer did not return a version.' : 'This job was stopped before it finished.')}</small>
    </span>
    <span className="jobs-dock-attempt">Attempt {stalled.attempt}</span>
    <button onClick={() => { setRetrying(true); void onRetry(stalled).finally(() => setRetrying(false)) }} disabled={retrying} className="jobs-dock-action">{retrying ? 'Queuing…' : 'Retry'}</button>
    <button onClick={onOpen} className="jobs-dock-action secondary">Refresh</button>
    <button onClick={() => onDismiss(stalled.id)} aria-label="Dismiss job failure"><X size={15} /></button>
  </div>
}

function PairingGate({ onPaired }: { onPaired: () => void }) {
  const [code, setCode] = useState(''); const [busy, setBusy] = useState(false); const [error, setError] = useState<string>()
  const claim = async () => { setBusy(true); setError(undefined); try { await studioApi.claimPairing(code); onPaired() } catch (reason) { setError(reason instanceof Error ? reason.message : 'Pairing failed.') } finally { setBusy(false) } }
  return <main className="pairing-gate"><div className="studio-mark"><Film /><span>F</span></div><p className="eyebrow">Framewright tablet pairing</p><h1>Connect to this workstation</h1><p>Enter the eight-digit code shown in Framewright on the Windows workstation. Provider keys never leave that machine.</p><form onSubmit={event => { event.preventDefault(); void claim() }}><label>Pairing code<input autoFocus inputMode="numeric" autoComplete="one-time-code" maxLength={8} pattern="[0-9]{8}" value={code} onChange={event => setCode(event.target.value.replace(/\D/g, '').slice(0, 8))} /></label>{error && <span role="alert">{error}</span>}<button className="primary" disabled={busy || code.length !== 8}>{busy ? 'Pairing...' : 'Pair tablet'}</button></form></main>
}




function AgentActivityPanel({ available, enabled, detail, activity, proposals, loadError, shots, onToggleEnabled, onClose, onRefresh, onUpdated, onApply }: { available: boolean; enabled: boolean; detail: string; activity: AgentActivityEntry[]; proposals: ShotRevisionProposalSummary[]; loadError?: string; shots: ShotSummary[]; onToggleEnabled: () => void; onClose: () => void; onRefresh: () => void; onUpdated: () => void; onApply: (proposal: ShotRevisionProposalSummary) => Promise<string | undefined> }) {
  const [editing, setEditing] = useState<ShotRevisionProposalSummary>()
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string>()
  const act = async (operation: () => Promise<unknown>) => { setBusy(true); setFailure(undefined); try { await operation(); onUpdated() } finally { setBusy(false) } }
  // Applying is the artist's move, so its refusal belongs on the card rather
  // than in a toast that disappears before it is read.
  const apply = async (proposal: ShotRevisionProposalSummary) => { setBusy(true); setFailure(undefined); try { setFailure(await onApply(proposal)) } finally { setBusy(false) } }
  return <aside className="agent-activity-panel" data-testid="agent-activity-panel" role="dialog" aria-labelledby="agent-activity-title">
    <header><div><p className="eyebrow">Optional</p><h2 id="agent-activity-title">Agent activity</h2></div><button onClick={onClose} aria-label="Close agent activity"><X /></button></header>
    <p className="agent-intro">An AI agent running in your browser can look at your project and suggest changes. Nothing here is needed to use Framewright, and a suggestion only changes a shot after you apply it.</p>
    <section className={`agent-availability ${available ? 'available' : ''}`}><CircleDot size={17} /><div><strong>{available ? 'WebMCP available' : enabled ? 'WebMCP unavailable' : 'WebMCP paused'}</strong><p>{detail}</p></div><button data-testid="agent-tools-toggle" onClick={onToggleEnabled}>{enabled ? 'Pause tools' : 'Enable tools'}</button></section>
    <section><div className="agent-section-title"><h3>Suggested changes</h3><button onClick={onRefresh}><RefreshCw size={14} />Refresh</button></div>
      {loadError && <p role="alert">{loadError}</p>}
      {!loadError && proposals.length === 0 && <p className="agent-empty">No agent proposals yet. Your shots are unchanged.</p>}
      {proposals.map(proposal => { const shot = shots.find(item => item.id === proposal.shotId); const draft = editing?.id === proposal.id ? editing : proposal; return <article className="proposal-card" key={proposal.id} data-testid="agent-proposal-card">
        <div className="proposal-heading"><div><span>{shot?.code ?? 'Shot'} · base v{proposal.baseVersion}</span><strong>{proposal.state}</strong></div><em>{proposal.desiredMediaType}</em></div>
        <div className="proposal-diff"><div><small>Before · shot intent</small><p>{shot?.description ?? 'Shot no longer available.'}</p><p>{shot?.action}</p></div><div><small>After · proposed direction</small>{proposal.state === 'Pending' ? <><textarea aria-label="Proposed creative direction" value={draft.creativeDirection} maxLength={1000} onChange={event => setEditing({ ...draft, creativeDirection: event.target.value })} /><textarea aria-label="Proposal rationale" value={draft.rationale} maxLength={600} onChange={event => setEditing({ ...draft, rationale: event.target.value })} /></> : <><p>{proposal.creativeDirection}</p><p>{proposal.rationale}</p></>}</div></div>
        <div className="proposal-scope" data-testid="agent-proposal-scope"><span><strong>{proposal.noteIds.length}</strong> targeted {proposal.noteIds.length === 1 ? 'note' : 'notes'}</span><span><strong>{proposal.preservedConstraints.length}</strong> preserved</span>{proposal.preservedConstraints.map(rule => <em key={rule} title={rule}><LockKeyhole size={12} />{rule}</em>)}</div>
        <footer>{proposal.state === 'Pending' ? <><button disabled={busy || !editing || editing.id !== proposal.id} onClick={() => void act(() => studioApi.webMcpEditProposal(proposal.id, { creativeDirection: draft.creativeDirection, rationale: draft.rationale, desiredMediaType: draft.desiredMediaType }))}>Save edit</button><button className="secondary" disabled={busy} onClick={() => void act(() => studioApi.webMcpRejectProposal(proposal.id))}>Reject</button><button className="primary" disabled={busy} onClick={() => void act(() => studioApi.webMcpAcceptProposal(proposal.id))}><Check size={15} />Accept direction</button></>
          : proposal.state === 'Accepted' ? <><span>Nothing is generated by applying</span><button className="primary" disabled={busy} onClick={() => void apply(proposal)}><WandSparkles size={15} />Apply to revision</button></>
          : proposal.state === 'Applied' ? <><span>Applied · no provider was called</span><button disabled={busy} onClick={() => void apply(proposal)}><WandSparkles size={15} />Reopen instructions</button></>
          : <span>Rejected · no shot changes</span>}</footer>
        {failure && <p className="proposal-failure" role="alert" data-testid="agent-proposal-failure">{failure}</p>}
      </article> })}
    </section>
    <section><div className="agent-section-title"><h3>Recent activity</h3><span>{activity.length}</span></div>{activity.length === 0 ? <p className="agent-empty">No agent has used this project in this tab yet.</p> : <ol className="agent-log">{activity.map(item => <li key={item.id}><i className={item.state.toLowerCase()} /><div><strong>{item.tool}</strong><span>{item.message}</span></div><time>{new Date(item.at).toLocaleTimeString()}</time></li>)}</ol>}</section>
    <details className="agent-tool-list"><summary>What an agent can do here <span>{available ? `${FRAMEWRIGHT_WEBMCP_TOOL_NAMES.length} tools` : 'not connected'}</span></summary><div className="agent-tools">{FRAMEWRIGHT_WEBMCP_TOOL_NAMES.map(name => <code key={name}>{name}</code>)}</div></details>
  </aside>
}

function AssistantDrawer({ shotCode, busy, result, onClose, onAsk, onImplement }: { shotCode: string; busy: boolean; result: CodexAssistResponse | null; onClose: () => void; onAsk: (message: string) => void; onImplement: (direction: string) => void }) {
  const [message, setMessage] = useState('Make this shot more deliberate without breaking continuity.')
  const panel = useRef<HTMLElement>(null)
  // Deliberately NOT a modal: Codex advice is meant to be read alongside the
  // shot, so focus is moved in but not trapped. It is still restored on close —
  // otherwise dismissing the panel drops the user back at the top of the page.
  useEffect(() => {
    const restoreTo = document.activeElement as HTMLElement | null
    panel.current?.focus()
    return () => { if (restoreTo && document.contains(restoreTo)) restoreTo.focus() }
  }, [])
  return <aside ref={panel} tabIndex={-1} className="assistant-drawer" data-testid="assistant-drawer" role="dialog" aria-labelledby="assistant-title"><header><div className="codex-orb"><Sparkles /></div><div><p>Codex production partner</p><h2 id="assistant-title">{shotCode} directing pass</h2></div><button onClick={onClose} aria-label="Close Codex assistant"><X /></button></header>
    <div className="assistant-body">{busy && <div className="assistant-thinking"><LoaderCircle className="spin" /><strong>Reviewing the shot</strong><span>No files or generation jobs will be changed.</span></div>}{result && <article className="assistant-result"><div className="assistant-result-label"><BadgeCheck size={15} />{result.live ? 'Live Codex note' : 'Local fallback note'}</div><h3>{result.headline}</h3><div className="assistant-message">{result.message}</div>{result.findings.length > 0 && <><h4>Findings</h4><ul>{result.findings.map(item => <li key={item}>{item}</li>)}</ul></>}{result.suggestedActions.length > 0 && <><h4>Suggested next moves</h4><ul>{result.suggestedActions.map(item => <li key={item}>{item}</li>)}</ul></>}<div className="assistant-implementation"><strong>Ready to make it real?</strong><p>Use the current frame and this direction to create a new revision. You will choose the image engine before anything starts.</p><button className="primary" onClick={() => onImplement([result.message, ...result.findings, ...result.suggestedActions].filter(Boolean).join('\n'))}><WandSparkles size={16} />Make these changes</button></div></article>}{!busy && !result && <div className="assistant-empty"><Bot /><h3>Directing help, inside the shot</h3><p>Ask about composition, pacing, camera language, continuity, or first/last-frame strategy.</p></div>}</div>
    <form onSubmit={e => { e.preventDefault(); if (message.trim()) onAsk(message) }}><textarea value={message} onChange={e => setMessage(e.target.value)} aria-label="Ask Codex" /><button disabled={busy || !message.trim()}><Sparkles size={17} />Ask Codex</button></form>
  </aside>
}

function CommentComposer({ code, reference, text, setText, onSave, onClose }: { code: string; reference?: ReferenceSummary; text: string; setText: (value: string) => void; onSave: () => void; onClose: () => void }) {
  return <Dialog className="modal-backdrop" onClose={onClose} labelledBy="comment-title" initialFocus="textarea"><form className="comment-composer" onSubmit={e => { e.preventDefault(); onSave() }}><header><div><p className="eyebrow">{reference ? `Reference placement · ${code}` : `Pinned feedback · ${code}`}</p><h2 id="comment-title">{reference ? `Place ${reference.name}` : 'What should change?'}</h2></div><button type="button" onClick={onClose} aria-label="Close feedback composer"><X /></button></header>{reference && <div className="comment-reference-context"><div className="reference-swatch" style={{ '--accent': reference.accent } as React.CSSProperties}><span>{reference.name.slice(0, 1)}</span></div><span><strong>{reference.name} · v{reference.version}</strong><small>{reference.category} reference · {reference.lockedConstraint}</small></span><BadgeCheck size={17} /></div>}<textarea aria-label={reference ? 'Reference instruction' : 'Feedback'} value={text} onChange={e => setText(e.target.value)} placeholder={reference ? 'Example: use this image reference for this face…' : 'Be specific: subject, region, intended correction…'} /><p>{reference ? `The next generation will use ${reference.name} v${reference.version} at this exact location with your instruction.` : 'This note stays with the current version and is included when you regenerate.'}</p><footer><button type="button" className="secondary" onClick={onClose}>Cancel</button><button className="primary" disabled={!text.trim()}>{reference ? <BadgeCheck size={17} /> : <MessageCircle size={17} />}{reference ? 'Pin reference' : 'Pin feedback'}</button></footer></form></Dialog>
}

function CommandPalette({ studio, onClose, onWorkspace, onShot, onTool, onAsset }: { onAsset: (asset: AssetSummary) => void; studio: StudioSnapshot; onTool: OpenTool; onClose: () => void; onWorkspace: (workspace: Workspace) => void; onShot: (id: string) => void }) {
  const [query, setQuery] = useState('')
  const [activeIndex, setActiveIndex] = useState(0)
  const normalized = query.trim().toLowerCase()
  // Search the current project only. Keyboard navigation remains available
  // even if loading its library fails or returns after a project switch.
  const [assets, setAssets] = useState<AssetSummary[] | null>()
  useEffect(() => {
    let live = true
    void studioApi.assets().then(rows => {
      if (live) setAssets(rows.filter(a => !a.isArchived && (!a.revisionFamilyId || a.isCurrentRevision)))
    }).catch(() => { if (live) setAssets(null) })
    return () => { live = false }
  }, [studio.project.id])
  const media = normalized ? assets?.filter(a => a.projectId === studio.project.id &&
    [a.displayName, a.originalFileName, ...a.tags].join(' ').toLowerCase().includes(normalized)).slice(0, 12) ?? [] : []
  const workspaces = workspaceItems.filter(item =>
    (studio.shots.length || !['shot', 'review', 'sequence'].includes(item.id)) &&
    (!normalized || (item.label + ' ' + item.id).toLowerCase().includes(normalized)))
  const shots = studio.shots.filter(shot => !normalized || `${shot.code} ${shot.title} ${shot.description}`.toLowerCase().includes(normalized))
  const tools = normalized ? studioTools.filter(tool => matchesTool(tool, normalized)) : []
  const workspaceCount = workspaces.length + tools.length
  const mediaStart = workspaceCount + Math.min(6, shots.length)
  const actionCount = mediaStart + media.length
  useEffect(() => setActiveIndex(0), [normalized])
  const activate = (index: number) => {
    if (index < workspaces.length) onWorkspace(workspaces[index].id)
    else if (index < workspaceCount) onTool(tools[index - workspaces.length].id)
    else if (index >= mediaStart) { const asset = media[index - mediaStart]; if (asset) onAsset(asset) }
    else { const shot = shots[index - workspaceCount]; if (shot) onShot(shot.id) }
  }
  const handleKeys = (event: React.KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault()
      if (actionCount > 0) setActiveIndex(index => (index + (event.key === 'ArrowDown' ? 1 : -1) + actionCount) % actionCount)
    }
    if (event.key === 'Enter' && actionCount > 0) { event.preventDefault(); activate(activeIndex) }
  }
  // The arrow-key highlight used to be purely visual: no combobox role, no
  // aria-activedescendant, no option ids. A screen-reader user pressing ↑/↓
  // heard nothing at all. Every option now carries an id that the input points
  // at, which is what actually gets announced.
  const optionId = (index: number) => `command-option-${index}`
  useEffect(() => { document.getElementById(optionId(activeIndex))?.scrollIntoView({ block: 'nearest' }) }, [activeIndex])
  return <Dialog className="modal-backdrop command-backdrop" onClose={onClose} labelledBy="command-title" initialFocus="input"><section className="command-palette" data-testid="command-palette">
    <header><Search size={19} /><input value={query} onChange={event => setQuery(event.target.value)} onKeyDown={handleKeys} placeholder="Search shots, assets, tags and tools" aria-label="Find a shot or workspace" role="combobox" aria-expanded={actionCount > 0} aria-controls="command-results" aria-autocomplete="list" aria-activedescendant={actionCount > 0 ? optionId(activeIndex) : undefined} /><kbd>Esc</kbd></header>
    <h2 id="command-title" className="sr-only">Find a shot or workspace</h2>
    <div id="command-results" className="command-results" role="listbox" aria-label="Shots and workspaces">
      {workspaces.length > 0 && <div className="command-group" role="group" aria-label={normalized ? 'Matching workspaces' : 'Workspaces'}><p>{normalized ? 'Matching workspaces' : 'Workspaces'}</p>{workspaces.map((item, index) => <button key={item.id} id={optionId(index)} role="option" aria-selected={activeIndex === index} className={activeIndex === index ? 'active' : ''} onMouseEnter={() => setActiveIndex(index)} onClick={() => onWorkspace(item.id)}>{item.icon}<span><strong>{item.label}</strong><small>{item.hint}</small></span><ArrowRight size={16} /></button>)}</div>}
      {tools.length > 0 && <div className="command-group" role="group" aria-label="Matching tools"><p>Tools</p>{tools.map((item, i) => {
        const index = i + workspaces.length
        return <button key={item.id} role="option" id={optionId(index)} aria-selected={index === activeIndex} className={index === activeIndex ? 'active' : ''} onMouseEnter={() => setActiveIndex(index)} onClick={() => onTool(item.id)}><item.icon /><span><strong>{item.label}</strong><small>{item.detail}</small></span><ArrowRight size={16} /></button>
      })}</div>}
      {shots.length > 0 && <div className="command-group" role="group" aria-label={normalized ? 'Matching shots' : 'Shots'}><p>{normalized ? 'Matching shots' : 'Shots'}</p>{shots.slice(0, 6).map((shot, index) => { const actionIndex = workspaceCount + index; return <button key={shot.id} id={optionId(actionIndex)} role="option" aria-selected={activeIndex === actionIndex} className={activeIndex === actionIndex ? 'active' : ''} onMouseEnter={() => setActiveIndex(actionIndex)} onClick={() => onShot(shot.id)}><span className="command-code">{shot.code}</span><span><strong>{shot.title}</strong><small>{shot.stage} v{shot.version} · {approvalWords[shot.approval]}</small></span><ArrowRight size={16} /></button> })}</div>}
      {media.length > 0 && <div className="command-group" role="group" aria-label="Matching assets"><p>Assets</p>{media.map((asset, i) => {
        const index = i + mediaStart
        return <button key={asset.id} id={optionId(index)} role="option" aria-selected={activeIndex === index}
          className={activeIndex === index ? 'active' : ''} onMouseEnter={() => setActiveIndex(index)} onClick={() => onAsset(asset)}>
          {asset.kind === 'Image' ? <img className="command-thumb" src={asset.contentUrl} alt="" loading="lazy" /> : <Library />}
          <span><strong>{asset.displayName}</strong><small>{asset.kind} · v{asset.revisionNumber ?? 1}</small></span><ArrowRight size={16} />
        </button>
      })}</div>}
      {normalized && assets === null && <div role="status" className="command-empty">Asset search unavailable. You can still open tools and shots.</div>}
      {actionCount === 0 && assets !== null && <div role="status" className="command-empty">{assets ? 'No matches for “' + query + '”.' : 'Searching assets…'}</div>}
    </div>
    <footer><span><kbd>↑↓</kbd> Browse</span><span><kbd>Enter</kbd> Open</span><span><kbd>Esc</kbd> Close</span></footer>
  </section></Dialog>
}
