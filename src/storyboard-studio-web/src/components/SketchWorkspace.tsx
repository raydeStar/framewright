import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type ChangeEvent, type DragEvent as ReactDragEvent } from 'react'
import { BadgeCheck, Check, CircleAlert, Cloud, Cpu, Eye, EyeOff, FileCheck2, Gauge, Grid3X3, ImagePlus, LockKeyhole, ArrowLeft, Download, FolderOpen, Layers3, PenLine, Save, Scan, Redo2, Sparkles, Trash2, ZoomIn, ZoomOut, Undo2, Upload, UserRound, WandSparkles } from 'lucide-react'
import { studioApi } from '../api'
import Artwork from './Artwork'
import { BlockingInspector, BlockingLayer, BlockingPalette } from './BlockingKit'
import { createBlockingObject, drawBlockingObjects } from './blockingKitModel'
import type { AssetGenerationDraft, DraftWorkflowSummary, GenerationAdapterSummary, GenerationPurpose, GenerationRoute, PosePresetSummary, ReferenceSummary, ShotSummary, SketchContent, SketchObject, SketchObjectKind } from '../types'
import { createInkPainter, layersOf, type SketchTool } from '../ink'
import { readPad, storageKey, rememberDrawing, type PadInfo } from '../drawingFiles'
import DrawingFiles from './DrawingFiles'
import { InkLayers, InkTools, PaintOptions } from './InkControls'
import { useInkCanvas } from './useInkCanvas'
import './drawing.css'

type DraftRoute = 'fast' | 'precision'
type SketchDocument = SketchContent
type SaveState = { phase: 'loading' | 'dirty' | 'saving' | 'saved' | 'error'; at?: number; error?: string }
type ReferenceDirection = { role: string; note: string }

const EMPTY_DOCUMENT: SketchDocument = { strokes: [], labels: [], objects: [] }
const toolKeys: Record<string, SketchTool> = { b: 'pen', p: 'pen', e: 'eraser', v: 'select', t: 'text', i: 'sample', h: 'hand', l: 'line', r: 'rectangle', o: 'ellipse' }

/** Shot recovery and standalone drawings share the same ink format.
 * A saved shot always takes precedence over its local recovery copy. */
function restoreDocument(shotId: string): SketchDocument {
  const key = storageKey(shotId)
  try {
    // Carry over anything left behind by the old sessionStorage build.
    const legacy = sessionStorage.getItem(key)
    if (legacy && localStorage.getItem(key) === null) localStorage.setItem(key, legacy)
    const raw = localStorage.getItem(key)
    if (!raw) return EMPTY_DOCUMENT
    const parsed = JSON.parse(raw) as Partial<SketchDocument>
    return Array.isArray(parsed.strokes) && Array.isArray(parsed.labels) ? normalizeDocument(parsed as SketchDocument) : EMPTY_DOCUMENT
  } catch { return EMPTY_DOCUMENT }
}

function normalizeDocument(document: SketchContent): SketchDocument {
  return { strokes: document.strokes ?? [], labels: document.labels ?? [], objects: Array.isArray(document.objects) ? document.objects : [], layers: Array.isArray(document.layers) ? document.layers : undefined }
}

function buildPrompt(shot: ShotSummary, references: ReferenceSummary[]) {
  const authorityNames = references.map(reference => `${reference.name} v${reference.version}`).join(', ')
  const authorityDirection = authorityNames ? ` Preserve the approved reference versions for ${authorityNames}.` : ''
  return `${shot.description} ${shot.action} Camera: ${shot.camera}. Treat the sketch as composition and blocking, not finished anatomy.${authorityDirection} Keep all locked shot constraints intact.`
}

export default function SketchWorkspace({ shot, references, purpose = 'Draft', launch, assetDraft, authorityTarget, deliveryAspect, onLaunchConsumed, onOpenFrame, onJobQueued, onAssetJobQueued, onPictureSaved, onSwitchDrawing }: { shot: ShotSummary; references: ReferenceSummary[]; purpose?: GenerationPurpose; launch?: { id: number; prompt?: string; route?: DraftRoute; underlayAssetId?: string }; assetDraft?: AssetGenerationDraft; authorityTarget?: { referenceId: string; expectedVersion: number; description: string; lockedConstraint: string }; deliveryAspect?: number; onLaunchConsumed?: () => void; onOpenFrame: () => void; onJobQueued: () => void; onSwitchDrawing?: (draft: AssetGenerationDraft) => void; onPictureSaved?: (assetId: string) => void; onAssetJobQueued?: (job: import('../types').JobSummary) => void }) {
  const pad = Boolean(assetDraft?.padProjectId)
  const [filesOpen, setFilesOpen] = useState(false)
  const subjectId = assetDraft?.id ?? shot.id
  const subjectCode = assetDraft?.destination === 'authority' ? 'AUTHORITY' : pad ? 'DRAW' : assetDraft ? 'ASSET' : shot.code
  const [history, setHistory] = useState<SketchDocument[]>(() => [restoreDocument(subjectId)])
  const [historyIndex, setHistoryIndex] = useState(0)
  const [tool, setTool] = useState<SketchTool>('pen')
  const [blockingKitOpen, setBlockingKitOpen] = useState(false)
  const [selectedObjectId, setSelectedObjectId] = useState<string>()
  const [color, setColor] = useState(pad ? '#202737' : '#f4e4c1')
  const [width, setWidth] = useState(4)
  const [opacity, setOpacity] = useState(100)
  const [layerId, setLayerId] = useState('ink')
  const [layersOpen, setLayersOpen] = useState(pad)
  const [notice, setNotice] = useState('')
  const [exporting, setExporting] = useState(false)
  const [showGrid, setShowGrid] = useState(!pad)
  const [showUnderlay, setShowUnderlay] = useState(Boolean(assetDraft?.underlayAssetId || assetDraft?.revisionSource))
  const [importedUnderlay, setImportedUnderlay] = useState<string>()
  const [underlayAssetId, setUnderlayAssetId] = useState<string | undefined>(assetDraft?.underlayAssetId)
  const [sourcePixels, setSourcePixels] = useState(0)
  const [sourceAspect, setSourceAspect] = useState<number>()
  const [sourceStageSize, setSourceStageSize] = useState<{ width: number; height: number }>()
  const [compositionAssetId, setCompositionAssetId] = useState<string>()
  const [route, setRoute] = useState<DraftRoute>(assetDraft?.route ?? (purpose === 'Final' ? 'precision' : 'fast'))
  const [prompt, setPrompt] = useState(() => assetDraft?.initialPrompt || buildPrompt(shot, references))
  const [assetName, setAssetName] = useState(assetDraft?.name ?? '')
  const [selectedReferenceIds, setSelectedReferenceIds] = useState<string[]>([])
  const [referenceDirections, setReferenceDirections] = useState<Record<string, ReferenceDirection>>({})
  const [precisionAdapterId, setPrecisionAdapterId] = useState('codex-imagegen')
  const [assetGenerating, setAssetGenerating] = useState(false)
  const [assetElapsed, setAssetElapsed] = useState(0)
  const [textDraft, setTextDraft] = useState<{ x: number; y: number; value: string }>()
  const [saveState, setSaveState] = useState<SaveState>({ phase: 'loading' })
  const [revision, setRevision] = useState(0)
  const [hydrated, setHydrated] = useState(false)
  const [preparing, setPreparing] = useState(false)
  const [routeError, setRouteError] = useState<string>()
  const [adapters, setAdapters] = useState<GenerationAdapterSummary[]>([])
  const [draftWorkflow, setDraftWorkflow] = useState<DraftWorkflowSummary>()
  const [posePresets, setPosePresets] = useState<PosePresetSummary[]>([])
  const [dispatching, setDispatching] = useState(false)
  const [persistedSignature, setPersistedSignature] = useState<string>()
  const saveInFlight = useRef(false)
  const canvasRef = useRef<HTMLCanvasElement>(null)
  const stageShellRef = useRef<HTMLDivElement>(null)
  const fileRef = useRef<HTMLInputElement>(null)
  const sketchDoc = history[historyIndex]
  // A previous revision's green check must disappear in the same render as the edit.
  const signature = useMemo(() => assetDraft ? '' : JSON.stringify({
    creativeBrief: prompt, content: sketchDoc, underlayAssetId, compositionAssetId,
  }), [assetDraft, prompt, sketchDoc, underlayAssetId, compositionAssetId])
  const inkLayers = layersOf(sketchDoc)
  const selectedLayer = inkLayers.find(l => l.id === layerId) ?? inkLayers[inkLayers.length - 1]
  const usesComposition = Boolean(((showUnderlay || !pad) && underlayAssetId) || compositionAssetId || sketchDoc.strokes.length || sketchDoc.labels.length || sketchDoc.objects.length)
  const selectedObject = sketchDoc.objects.find(item => item.id === selectedObjectId)

  useEffect(() => {
    let cancelled = false
    void studioApi.posePresets().then(items => { if (!cancelled) setPosePresets(items) }).catch(() => { /* The built-in poses remain fully usable offline. */ })
    return () => { cancelled = true }
  }, [])

  const commit = useCallback((next: SketchDocument) => {
    setHistory(current => [...current.slice(0, historyIndex + 1), next].slice(-100))
    setHistoryIndex(index => Math.min(99, index + 1))
    // Any visual edit invalidates the last rasterized composition. Prompt-only
    // changes do not, so repeated generations can reuse the durable image.
    setCompositionAssetId(undefined)
  }, [historyIndex])

  useEffect(() => {
    let cancelled = false
    setHydrated(false)
    setSaveState({ phase: 'loading' })
    if (assetDraft) {
      const info = assetDraft.padProjectId ? readPad(subjectId) : undefined
      const underlay = info?.underlayAssetId ?? assetDraft.underlayAssetId
      setHistory([restoreDocument(subjectId)])
      setHistoryIndex(0)
      setAssetName(info?.assetName ?? assetDraft.name)
      setPrompt(info?.prompt ?? assetDraft.initialPrompt)
      setUnderlayAssetId(underlay)
      setSourceAspect(info?.aspect && Number.isFinite(info.aspect) && info.aspect > 0 ? info.aspect : assetDraft.paperAspect)
      setSourcePixels(info?.pixels && Number.isFinite(info.pixels) ? info.pixels : 0)
      setSourceStageSize(undefined)
      setImportedUnderlay(underlay ? '/api/assets/' + underlay + '/content' : undefined)
      setShowUnderlay(info?.showUnderlay ?? Boolean(underlay || assetDraft.revisionSource))
      setSaveState({ phase: 'saved', at: Date.now() })
      setHydrated(true)
      return () => { cancelled = true }
    }
    void studioApi.sketch(shot.id).then(remote => {
      if (cancelled) return
      if (remote) {
        const restored = normalizeDocument(remote.content)
        setHistory([restored])
        setHistoryIndex(0)
        setPrompt(remote.creativeBrief)
        setUnderlayAssetId(remote.underlayAssetId)
        setCompositionAssetId(remote.compositionAssetId)
        if (remote.underlayAssetId) setImportedUnderlay(`/api/assets/${remote.underlayAssetId}/content`)
        setRevision(remote.revision)
        setPersistedSignature(JSON.stringify({ creativeBrief: remote.creativeBrief, content: restored, underlayAssetId: remote.underlayAssetId, compositionAssetId: remote.compositionAssetId }))
        setSaveState({ phase: 'saved', at: Date.parse(remote.updatedAt) })
      } else {
        setSaveState({ phase: 'dirty' })
      }
      setHydrated(true)
    }).catch(error => {
      if (cancelled) return
      setSaveState({ phase: 'error', error: error instanceof Error ? error.message : 'Could not load the sketch.' })
    })
    return () => { cancelled = true }
  }, [assetDraft, shot.id, subjectId])

  // A shot is composed in its project's delivery shape, so the exported composition
  // and the frame it guides match what the video will deliver. Asset drafts keep
  // their source image's shape instead.
  const stageAspect = assetDraft ? sourceAspect ?? (pad ? 16 / 9 : undefined) : deliveryAspect
  useLayoutEffect(() => {
    const shell = stageShellRef.current
    if (!shell || !stageAspect) { setSourceStageSize(undefined); return }
    const resize = () => {
      const rect = shell.getBoundingClientRect()
      const maxWidth = Math.min(rect.width - 26, 1800)
      const maxHeight = rect.height - 26
      if (maxWidth <= 0 || maxHeight <= 0) return
      if (maxWidth / maxHeight > stageAspect) setSourceStageSize({ width: maxHeight * stageAspect, height: maxHeight })
      else setSourceStageSize({ width: maxWidth, height: maxWidth / stageAspect })
    }
    resize()
    const observer = new ResizeObserver(resize)
    observer.observe(shell)
    return () => observer.disconnect()
  }, [stageAspect])

  useEffect(() => {
    if (!hydrated || !launch) return
    if (launch.prompt) setPrompt(launch.prompt)
    if (launch.route) setRoute(launch.route)
    if (launch.underlayAssetId) {
      setUnderlayAssetId(launch.underlayAssetId)
      setImportedUnderlay(`/api/assets/${launch.underlayAssetId}/content`)
      setShowUnderlay(true)
    }
    onLaunchConsumed?.()
  }, [hydrated, launch, onLaunchConsumed])

  useEffect(() => {
    void studioApi.generationAdapters().then(items => {
      setAdapters(items)
      const precision = items.filter(item => item.id !== 'local-proof' && item.routes.includes('PrecisionDraft') && item.purposes.includes(purpose))
      const preferred = precision.find(item => item.id === 'codex-imagegen' && item.canDispatch)
        ?? precision.find(item => item.id === 'openai-gpt-image' && item.canDispatch)
        ?? precision[0]
      if (preferred) setPrecisionAdapterId(preferred.id)
    }).catch(error => setRouteError(error instanceof Error ? error.message : 'Could not inspect generation adapters.'))
  }, [purpose])

  const revisesSelectedImage = Boolean(assetDraft?.revisionSource?.imageAssetId && underlayAssetId)

  useEffect(() => {
    if (assetDraft && !revisesSelectedImage) return
    // Only the answer to the latest question is shown. The question changes as
    // soon as a saved sketch with marks loads, and an earlier answer arriving
    // after it would name a route the draft no longer takes.
    let live = true
    void studioApi.draftWorkflow(shot.id, revisesSelectedImage ? false : usesComposition, revisesSelectedImage)
      .then(workflow => { if (live) setDraftWorkflow(workflow) })
      .catch(() => { if (live) setDraftWorkflow(undefined) })
    return () => { live = false }
  }, [assetDraft, shot.id, usesComposition, revisesSelectedImage])

  useEffect(() => {
    if (!assetGenerating) { setAssetElapsed(0); return }
    const started = Date.now()
    const timer = window.setInterval(() => setAssetElapsed(Math.floor((Date.now() - started) / 1000)), 1000)
    return () => window.clearInterval(timer)
  }, [assetGenerating])

  useEffect(() => {
    if (!hydrated) return
    try {
      const padInfo: PadInfo | undefined = pad ? { assetName, prompt, underlayAssetId, showUnderlay, aspect: sourceAspect, pixels: sourcePixels, modified: Date.now() } : undefined
      localStorage.setItem(storageKey(subjectId), JSON.stringify({ ...sketchDoc, padInfo }))
      if (assetDraft?.padProjectId) rememberDrawing(assetDraft.padProjectId, subjectId)
    } catch {
      if (assetDraft) {
        setSaveState({ phase: 'error', error: 'Browser storage is full or unavailable. Download a PNG before leaving.' })
        return
      }
    }
    if (assetDraft) {
      setSaveState({ phase: 'saved', at: Date.now() })
      return
    }
    if (signature === persistedSignature) return
    // A changed signature already marks the edit unsaved. Undo within the
    // debounce window restores the saved state without another server write.
    setSaveState(current => current.phase === 'error' ? { phase: 'dirty' } : current)
    const timer = window.setTimeout(() => {
      if (saveInFlight.current) return
      saveInFlight.current = true
      setSaveState({ phase: 'saving' })
      void studioApi.saveSketch(shot.id, { expectedRevision: revision, creativeBrief: prompt, content: sketchDoc, underlayAssetId, compositionAssetId }).then(saved => {
        setPersistedSignature(signature)
        setRevision(saved.revision)
        setSaveState({ phase: 'saved', at: Date.parse(saved.updatedAt) })
      }).catch(error => setSaveState({ phase: 'error', error: error instanceof Error ? error.message : 'Sketch save failed.' }))
        .finally(() => { saveInFlight.current = false })
    }, 550)
    return () => window.clearTimeout(timer)
  }, [assetDraft, assetName, compositionAssetId, hydrated, pad, persistedSignature, prompt, revision, signature, shot.id, showUnderlay, sketchDoc, sourceAspect, sourcePixels, subjectId, underlayAssetId])

  // Escape for the route packet is handled by <Dialog>'s native `cancel` event.

  useEffect(() => {
    const shortcuts = (event: KeyboardEvent) => {
      const target = event.target as HTMLElement
      if (document.querySelector('dialog[open]') || target.closest('input, textarea, select, [contenteditable]')) return
      const key = event.key.toLowerCase()
      if (!event.ctrlKey && !event.metaKey && !event.altKey) {
        if (toolKeys[key]) setTool(toolKeys[key])
        if (key === '[' || key === ']') setWidth(value => Math.max(1, Math.min(64, value + (key === ']' ? 1 : -1))))
      }
      if ((event.ctrlKey || event.metaKey) && key === 'z') {
        event.preventDefault()
        setCompositionAssetId(undefined)
        if (event.shiftKey) setHistoryIndex(index => Math.min(history.length - 1, index + 1))
        else setHistoryIndex(index => Math.max(0, index - 1))
      }
      if ((event.key === 'Delete' || event.key === 'Backspace') && selectedObjectId) {
        event.preventDefault()
        commit({ ...sketchDoc, objects: sketchDoc.objects.filter(item => item.id !== selectedObjectId) })
        setSelectedObjectId(undefined)
      }
    }
    window.addEventListener('keydown', shortcuts)
    return () => window.removeEventListener('keydown', shortcuts)
  }, [commit, history.length, selectedObjectId, sketchDoc])

  const { view, fit, zoomBy, pointFromEvent, hand, handlers } = useInkCanvas({
    doc: sketchDoc, layer: selectedLayer, commit, width, opacity, color, tool, canEdit: hydrated,
    onSample: c => { setColor(c); setTool('pen') }, canvasRef, report: setNotice,
  })

  useEffect(() => {
    if (!notice) return
    const timer = window.setTimeout(() => setNotice(''), 5000)
    return () => window.clearTimeout(timer)
  }, [notice])

  const saveText = () => {
    if (!textDraft?.value.trim()) { setTextDraft(undefined); return }
    commit({ ...sketchDoc, labels: [...sketchDoc.labels, { id: crypto.randomUUID(), x: textDraft.x, y: textDraft.y, text: textDraft.value.trim() }] })
    setTextDraft(undefined)
  }

  const importImage = (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0]
    if (!file) return
    setSaveState({ phase: 'saving' })
    void studioApi.uploadImage(file, file.name).then(asset => {
      setImportedUnderlay(asset.contentUrl)
      setUnderlayAssetId(asset.id)
      setSourcePixels(0)
      setSourceAspect(undefined)
      if (assetDraft) setSourceStageSize(undefined)
      setCompositionAssetId(undefined)
      setShowUnderlay(true)
      setSaveState({ phase: 'dirty' })
    }).catch(error => setSaveState({ phase: 'error', error: error instanceof Error ? error.message : 'Underlay import failed.' }))
    event.target.value = ''
  }

  const aspect = stageAspect ?? 16 / 9
  const targetSize = Math.min(4096, Math.max(1920, sourcePixels))
  const pixelWidth = Math.max(1, Math.round(targetSize * Math.min(1, aspect)))
  const pixelHeight = Math.max(1, Math.round(targetSize / Math.max(1, aspect)))
  const exportComposition = () => new Promise<Blob>((resolve, reject) => {
    const source = canvasRef.current
    if (!source) { reject(new Error('The sketch canvas is unavailable.')); return }
    // Pan, zoom and monitor resolution must never end up in the picture.
    const width = pad ? pixelWidth : source.width
    const height = pad ? pixelHeight : source.height
    const output = document.createElement('canvas')
    output.width = width
    output.height = height
    const context = output.getContext('2d')
    if (!context) { reject(new Error('The composition could not be exported.')); return }
    context.fillStyle = pad ? '#f7f5ef' : '#ded7c7'
    context.fillRect(0, 0, width, height)
    const finish = () => {
      // Ink is light so it reads on the dark sketch surface, but the composition is
      // exported on light paper; draw strokes as their dark counterpart so the
      // image model can actually see them.
      if (pad) {
        const ink = document.createElement('canvas')
        ink.width = width
        ink.height = height
        createInkPainter()(ink, sketchDoc, width / source.clientWidth)
        context.drawImage(ink, 0, 0)
      } else {
        context.filter = 'invert(1) hue-rotate(180deg)'
        context.drawImage(source, 0, 0)
        context.filter = 'none'
      }
      drawBlockingObjects(context, sketchDoc.objects, width, height)
      const scale = pad ? width / source.clientWidth : window.devicePixelRatio || 1
      context.font = `${Math.round(15 * scale)}px system-ui, sans-serif`
      context.textBaseline = 'top'
      for (const label of sketchDoc.labels) {
        const x = label.x * width
        const y = label.y * height
        const metrics = context.measureText(label.text)
        context.fillStyle = '#f1ecdf'
        context.fillRect(x - 5 * scale, y - 3 * scale, metrics.width + 10 * scale, 22 * scale)
        context.fillStyle = '#4a433b'
        context.fillText(label.text, x, y)
      }
      output.toBlob(blob => blob ? resolve(blob) : reject(new Error('The composition could not be encoded.')), 'image/png')
    }
    if (showUnderlay && importedUnderlay) {
      const image = new Image()
      image.crossOrigin = 'anonymous'
      image.onload = () => {
        // Asset and authority revision work uses the selected image as source
        // material. Shot sketch underlays stay faint because they are tracing
        // guides rather than pixels approved as the generation base.
        context.globalAlpha = assetDraft ? 1 : .3
        const scale = Math.min(width / image.naturalWidth, height / image.naturalHeight)
        const drawWidth = image.naturalWidth * scale
        const drawHeight = image.naturalHeight * scale
        context.drawImage(image, (width - drawWidth) / 2, (height - drawHeight) / 2, drawWidth, drawHeight)
        context.globalAlpha = 1
        finish()
      }
      image.onerror = () => reject(new Error('The imported underlay could not be rendered.'))
      image.src = importedUnderlay
      return
    }
    finish()
  })

  const savePicture = async (download: boolean) => {
    if (!assetDraft || exporting) return
    setExporting(true)
    try {
      const blob = await exportComposition()
      const name = (assetName.trim().replace(/[\\/:*?"<>|]/g, '-').slice(0, 96) || 'Drawing') + '.png'
      if (download) {
        const link = document.createElement('a')
        link.href = URL.createObjectURL(blob)
        link.download = name
        link.click()
        window.setTimeout(() => URL.revokeObjectURL(link.href), 5000)
      } else {
        const asset = await studioApi.uploadImage(blob, name)
        if (asset.isArchived) throw new Error('This picture already exists in the archive. Restore it in Assets.')
        onPictureSaved?.(asset.id)
      }
    } catch (error) {
      setNotice(error instanceof Error ? error.message : 'The PNG could not be saved.')
    } finally {
      setExporting(false)
    }
  }

  const prepareRoute = async () => {
    setPreparing(true)
    setRouteError(undefined)
    try {
      let nextCompositionAssetId = compositionAssetId
      const hasMarks = Boolean(sketchDoc.strokes.length || sketchDoc.labels.length || sketchDoc.objects.length)
      const hasComposition = Boolean((showUnderlay && underlayAssetId) || hasMarks)
      // With no drawn change, pass the selected image itself to the configured
      // ComfyUI image-edit workflow instead of inventing a blank composition.
      // or GPT Image Edit. Re-rasterizing it as a faint sketch underlay made the
      // provider lose detail and the user's exact selected-version intent.
      if (assetDraft && (showUnderlay || !pad) && underlayAssetId && !hasMarks) nextCompositionAssetId = underlayAssetId
      if (!nextCompositionAssetId && (!assetDraft || hasComposition)) {
        const blob = await exportComposition()
        const asset = await studioApi.uploadImage(blob, `${subjectCode.toLowerCase()}-sketch-r${revision}.png`)
        nextCompositionAssetId = asset.id
      }
      if (assetDraft) {
        const adapterId = route === 'fast' ? 'comfyui-fast-draft' : precisionAdapterId
        const adapter = adapters.find(item => item.id === adapterId)
        if (!adapter?.canDispatch) throw new Error(adapter?.detail ?? `${route === 'fast' ? 'ComfyUI' : 'The precision image engine'} is not ready.`)
        const assignments = selectedReferenceIds.map(id => {
          const reference = assetDraft.references.find(item => item.assetId === id)
          const direction = referenceDirections[id] ?? { role: 'General visual reference', note: '' }
          return `- ${reference?.label ?? id}: ${direction.role}${direction.note.trim() ? `. ${direction.note.trim()}` : ''}`
        })
        const generationBrief = assignments.length
          ? `${prompt.trim()}\n\nREFERENCE ASSIGNMENTS:\n${assignments.join('\n')}\nUse only the assigned traits from each reference; do not blend their subjects, crops, poses, or backgrounds.`
          : prompt.trim()
        setCompositionAssetId(nextCompositionAssetId)
        setAssetGenerating(true)
        const job = await studioApi.generateAssetImage({
          name: assetName.trim(),
          creativeBrief: generationBrief,
          route: route === 'fast' ? 'FastDraft' : 'PrecisionDraft',
          adapterId,
          compositionAssetId: nextCompositionAssetId,
          referenceAssetIds: selectedReferenceIds,
          revisionFamilyId: assetDraft.revisionFamilyId,
          parentAssetId: assetDraft.parentAssetId,
          useCurrentFrame: revisesSelectedImage,
          authorityTarget,
        })
        onAssetJobQueued?.(job)
        return
      }
      const saved = await studioApi.saveSketch(shot.id, {
        expectedRevision: revision,
        creativeBrief: prompt,
        content: sketchDoc,
        underlayAssetId,
        compositionAssetId: nextCompositionAssetId,
      })
      setCompositionAssetId(nextCompositionAssetId)
      setRevision(saved.revision)
      // Compare with the submitted editor state. The API normalizes objects and
      // returns null for absent IDs, which would otherwise trigger another save.
      setPersistedSignature(JSON.stringify({ creativeBrief: prompt, content: sketchDoc, underlayAssetId, compositionAssetId: nextCompositionAssetId }))
      setSaveState({ phase: 'saved', at: Date.parse(saved.updatedAt) })
      const prepared = await studioApi.prepareManifest(shot.id, {
        expectedShotVersion: shot.version,
        expectedSketchRevision: saved.revision,
        route: (route === 'fast' ? 'FastDraft' : 'PrecisionDraft') as GenerationRoute,
        purpose,
      })
      const adapterId = route === 'fast' ? 'comfyui-fast-draft' : precisionAdapterId
      const adapter = adapters.find(item => item.id === adapterId)
      if (!adapter?.canDispatch) throw new Error(adapter?.detail ?? `${route === 'fast' ? 'ComfyUI' : 'The precision image engine'} is not ready.`)
      setDispatching(true)
      await studioApi.dispatchManifest(prepared.id, prepared.manifestHash, adapterId)
      onJobQueued()
      onOpenFrame()
    } catch (error) {
      setRouteError(error instanceof Error ? error.message : 'Could not prepare the route manifest.')
    } finally {
      setPreparing(false)
      setDispatching(false)
      setAssetGenerating(false)
    }
  }

  const saved = saveState.phase === 'saved' && (!!assetDraft || signature === persistedSignature)
  const referenceLimit = route === 'fast' ? 3 : 8
  const precisionAdapters = adapters.filter(item => item.id !== 'local-proof' && item.routes.includes('PrecisionDraft') && item.purposes.includes(purpose))
  // The footer speaks for the engine this route would use, not for the form.
  const selectedEngine = adapters.find(item => item.id === (route === 'fast' ? 'comfyui-fast-draft' : precisionAdapterId))
  const selectedPrecisionAdapter = precisionAdapters.find(item => item.id === precisionAdapterId)
  const addBlockingObject = (kind: SketchObjectKind, placement?: { x: number; y: number }) => {
    const kindCount = sketchDoc.objects.filter(item => item.kind === kind).length
    const next = createBlockingObject(kind, kindCount + 1)
    const humanSlots = [.34, .66, .5, .18, .82]
    const offset = Math.min(.18, sketchDoc.objects.length * .035)
    next.x = placement?.x ?? (kind === 'Human' ? humanSlots[kindCount % humanSlots.length] : Math.min(.8, .42 + offset))
    next.y = placement?.y ?? (kind === 'Human' ? .52 : .58)
    commit({ ...sketchDoc, objects: [...sketchDoc.objects, next] })
    setLayersOpen(false)
    setSelectedObjectId(next.id)
    setTool('select')
    setBlockingKitOpen(false)
  }
  const dropBlockingObject = (event: ReactDragEvent<HTMLDivElement>) => {
    const kind = event.dataTransfer.getData('application/x-framewright-blocker') as SketchObjectKind
    if (!['Human', 'Chair', 'Table', 'Doorway', 'Arrow', 'Block'].includes(kind)) return
    event.preventDefault()
    const rect = event.currentTarget.getBoundingClientRect()
    addBlockingObject(kind, {
      x: Math.min(.96, Math.max(.04, (event.clientX - rect.left) / rect.width)),
      y: Math.min(.96, Math.max(.04, (event.clientY - rect.top) / rect.height)),
    })
  }
  const updateBlockingObject = (next: SketchObject) => commit({ ...sketchDoc, objects: sketchDoc.objects.map(item => item.id === next.id ? next : item) })
  const duplicateBlockingObject = (item: SketchObject) => {
    const copy = structuredClone(item)
    copy.id = crypto.randomUUID(); copy.label = `${item.label || item.kind} copy`; copy.x = item.x < .5 ? Math.min(.86, item.x + .32) : Math.max(.14, item.x - .32); copy.y = item.y
    commit({ ...sketchDoc, objects: [...sketchDoc.objects, copy] }); setSelectedObjectId(copy.id); setTool('select')
  }
  const deleteBlockingObject = (id: string) => { commit({ ...sketchDoc, objects: sketchDoc.objects.filter(item => item.id !== id) }); setSelectedObjectId(undefined) }
  const fastWorkflowLabel = assetDraft
    ? revisesSelectedImage
      ? draftWorkflow ? `${draftWorkflow.name} · ${draftWorkflow.mode}` : 'ComfyUI · loading current-frame edit'
      : usesComposition
      ? 'ComfyUI workflow · Sketch guided'
      : selectedReferenceIds.length > 0 || Boolean(assetDraft.revisionSource?.imageAssetId)
        ? 'ComfyUI workflow · Reference compose'
        : 'ComfyUI workflow · Text guided'
    : draftWorkflow
      ? `${draftWorkflow.name} · ${draftWorkflow.mode}`
      : 'ComfyUI · loading workflow'

  return <main className={'workspace shot-workspace sketch-workspace' + (pad ? ' drawing-pad' : '')} data-testid="sketch-workspace">
    <aside className="drawing-sidebar">
      <button className="drawing-back" onClick={onOpenFrame} aria-label={assetDraft ? 'Return to library' : 'Current frame'}>
        <ArrowLeft size={16} /><span>{assetDraft?.destination === 'authority' ? 'Reference' : assetDraft ? 'Library' : 'Frame'}</span>
      </button>
      <InkTools value={tool} change={setTool} openKit={() => setBlockingKitOpen(value => !value)} kitOpen={blockingKitOpen} />
      <button className="ink-indicator" title="Brush and layers" aria-label="Show brush settings" onClick={() => setLayersOpen(true)}>
        <i style={{ background: color }} /><span>{width} px</span>
      </button>
    </aside>

    <section className="shot-center sketch-center">
      <div className="canvas-toolbar sketch-toolbar">
        {pad && <button className="ink-tab" aria-label="New or open drawing" title="New or open drawing" onClick={() => setFilesOpen(true)}
          disabled={!hydrated || saveState.phase === 'error' || exporting}><FolderOpen size={17} /><span>Files</span></button>}
        <button className="ink-tab" aria-label="Brush and layers" title="Brush and layers" aria-pressed={layersOpen} onClick={() => setLayersOpen(!layersOpen)}><Layers3 size={17} /><span>Layers</span></button>
        <div className="canvas-title"><span>{subjectCode}</span><strong>{assetDraft ? assetName || 'New visual asset' : 'Composition sketch'}</strong><em>{assetDraft?.destination === 'authority' ? 'Selected reference' : assetDraft ? 'Library concept' : saved ? `Saved · r${revision}` : 'Working'}</em></div>
        <div className="toolbar-actions sketch-toolbar-actions">
          <span className={`save-state ${saved ? 'ok' : saveState.phase === 'error' ? 'failed' : ''}`} role="status" title={saveState.error ?? (saveState.at ? 'Last saved ' + new Date(saveState.at).toLocaleTimeString() : undefined)}>
            {saved ? <><Check size={13} />{assetDraft ? 'Draft saved locally' : 'Saved to studio'}</> : saveState.phase === 'error' ? <><CircleAlert size={13} />Save needs attention</> : <><Upload size={13} />{saveState.phase === 'loading' ? 'Loading sketch' : saveState.phase === 'saving' ? assetDraft ? 'Saving draft' : 'Saving to studio' : 'Unsaved changes'}</>}
          </span>
          <button aria-label="Undo sketch action" title="Undo" disabled={historyIndex === 0} onClick={() => { setCompositionAssetId(undefined); setHistoryIndex(index => index - 1) }}><Undo2 size={17} /></button>
          <button aria-label="Redo sketch action" title="Redo" disabled={historyIndex >= history.length - 1} onClick={() => { setCompositionAssetId(undefined); setHistoryIndex(index => index + 1) }}><Redo2 size={17} /></button>
          <button aria-label="Clear sketch" title="Clear" disabled={!sketchDoc.strokes.length && !sketchDoc.labels.length && !sketchDoc.objects.length} onClick={() => { commit(EMPTY_DOCUMENT); setSelectedObjectId(undefined) }}><Trash2 size={17} /></button>
        </div>
      </div>

      {filesOpen && assetDraft?.padProjectId && onSwitchDrawing && <DrawingFiles project={assetDraft.padProjectId} current={subjectId} onClose={() => setFilesOpen(false)} onSwitch={onSwitchDrawing} />}
      {blockingKitOpen && <BlockingPalette onAdd={addBlockingObject} />}

      <div className="sketch-stage-shell" ref={stageShellRef}>
        <div className={`sketch-stage ${assetDraft && sourceAspect ? 'source-aspect' : ''} ${sourceStageSize ? 'fitted' : ''}`} style={{ ...sourceStageSize, transform: `translate(${view.x}px, ${view.y}px) scale(${view.zoom})` }} data-testid="sketch-canvas" aria-busy={!hydrated} onDragOver={event => { if (event.dataTransfer.types.includes('application/x-framewright-blocker')) { event.preventDefault(); event.dataTransfer.dropEffect = 'copy' } }} onDrop={dropBlockingObject}>
          {showUnderlay && (importedUnderlay ? <img className={assetDraft ? 'revision-source-image' : ''} src={importedUnderlay} onLoad={event => { setSourcePixels(Math.max(event.currentTarget.naturalWidth, event.currentTarget.naturalHeight)); if (assetDraft && event.currentTarget.naturalWidth > 0 && event.currentTarget.naturalHeight > 0) setSourceAspect(event.currentTarget.naturalWidth / event.currentTarget.naturalHeight) }} alt={assetDraft?.revisionSource ? `${assetDraft.revisionSource.label} version ${assetDraft.revisionSource.version} selected as revision source` : 'Imported sketch underlay'} /> : assetDraft?.revisionSource ? <Artwork className="revision-source-image" variant={assetDraft.revisionSource.visualVariant} label={`${assetDraft.revisionSource.label} version ${assetDraft.revisionSource.version} text reference preview`} /> : <Artwork variant={shot.visualVariant} muted label="Current frame underlay" />)}
          <div className="sketch-paper" />
          {showGrid && <div className="sketch-grid" aria-hidden="true"><i /><i /><i /><i /></div>}
          <div className="sketch-safe-frame" aria-hidden="true" />
          <canvas ref={canvasRef} aria-label={tool === 'text' ? 'Sketch canvas. Click to place text.' : 'Sketch canvas. Draw with mouse, touch, or pen.'}
            data-tool={hand ? 'hand' : tool} {...handlers}
            onClick={event => {
              if (tool !== 'text' || hand || !hydrated) return
              const point = pointFromEvent(event)
              setTextDraft({ x: point.x, y: point.y, value: '' })
            }} />
          <BlockingLayer objects={sketchDoc.objects} selectedId={selectedObjectId} interactive={tool === 'select' && !hand} onSelect={id => { setSelectedObjectId(id); if (id) setLayersOpen(false) }} onCommit={objects => commit({ ...sketchDoc, objects })} />
          {sketchDoc.labels.map(label => <span key={label.id} className="sketch-label" style={{ left: `${label.x * 100}%`, top: `${label.y * 100}%` }}>{label.text}</span>)}
          {textDraft && <form className="sketch-text-entry" style={{ left: `${textDraft.x * 100}%`, top: `${textDraft.y * 100}%` }} onSubmit={event => { event.preventDefault(); saveText() }}><input autoFocus aria-label="Sketch text" placeholder="Type a note" value={textDraft.value} onChange={event => setTextDraft({ ...textDraft, value: event.target.value })} onBlur={saveText} /></form>}
          {!sketchDoc.strokes.length && !sketchDoc.labels.length && !sketchDoc.objects.length && !pad && !assetDraft?.revisionSource && <div className="sketch-empty"><PenLine /><strong>{assetDraft ? 'Sketch optional' : 'Block the shot'}</strong><span>{assetDraft ? 'Leave this blank to generate from your brief and selected references. Draw only when you want to control placement or framing.' : <>Draw freely or open the <b>+</b> Blocking Kit for poseable people, props, and staging.</>}</span></div>}
          {!sketchDoc.strokes.length && !sketchDoc.labels.length && !sketchDoc.objects.length && assetDraft?.revisionSource && <div className="revision-source-caption"><BadgeCheck size={15} /><span><strong>{assetDraft.revisionSource.label} v{assetDraft.revisionSource.version} is the base</strong><small>{assetDraft.revisionSource.imageAssetId ? 'Generate now to revise this image, or draw over it to direct composition changes.' : 'This revision has text reference but no approved source image. Generate from its identity and constraints, or sketch optional composition.'}</small></span></div>}
          <div className="sketch-stage-meta"><span>{subjectCode} / SKETCH</span><span>{assetDraft?.destination === 'authority' ? 'New reference revision' : assetDraft ? 'Reusable library image' : shot.camera}</span></div>
        </div>
      </div>

      {notice && <div role="alert" className="drawing-alert">{notice}</div>}
      <div className="sketch-controls">
        {sketchDoc.objects.length > 0 && <div className="control-group blocking-count"><UserRound size={14} /><strong>{sketchDoc.objects.filter(item => item.kind === 'Human').length}</strong><span>people</span><strong>{sketchDoc.objects.filter(item => item.kind !== 'Human').length}</strong><span>objects</span></div>}
        <div className="canvas-zoom">
          <button aria-label="Zoom out" disabled={view.zoom <= .25} onClick={() => zoomBy(.8)}><ZoomOut size={16} /></button>
          <output>{Math.round(view.zoom * 100)}%</output>
          <button aria-label="Zoom in" disabled={view.zoom >= 8} onClick={() => zoomBy(1.25)}><ZoomIn size={16} /></button>
          <button onClick={fit} aria-label="Fit canvas" title="Fit canvas (0)"><Scan size={15} /><span>Fit</span></button>
        </div>
        <div className="control-spacer" />
        <input ref={fileRef} className="sr-only" type="file" accept="image/*" aria-label="Choose sketch underlay image" onChange={importImage} />
        <button aria-label="Import underlay" title="Import underlay" onClick={() => fileRef.current?.click()}><ImagePlus size={16} /><span>Import underlay</span></button>
        <button aria-label="Underlay" title="Show source image" disabled={pad && !importedUnderlay} aria-pressed={showUnderlay} onClick={() => { setShowUnderlay(value => !value); setCompositionAssetId(undefined) }}>{showUnderlay ? <Eye size={16} /> : <EyeOff size={16} />}<span>Underlay</span></button>
        <button aria-label="Grid" title="Show grid" aria-pressed={showGrid} onClick={() => setShowGrid(value => !value)}><Grid3X3 size={16} /><span>Grid</span></button>
      </div>
    </section>

    {layersOpen ? <aside className="drawing-inspector" aria-label="Drawing properties">
      <header><p className="eyebrow">{pad ? 'Drawing pad' : 'Composition'}</p>
        <button className="secondary" onClick={() => setLayersOpen(false)}><Sparkles size={15} />Image settings</button>
      </header>
      <div className="draw-scroll">
        <div className="draw-brush">
          {pad && <label className="drawing-name">Drawing name<input value={assetName} maxLength={96} onChange={e => setAssetName(e.target.value)} /></label>}
          <PaintOptions {...{ color, setColor, width, setWidth, opacity, setOpacity, tool, pad }} />
        </div>
        <div className="draw-stack">
          <InkLayers doc={sketchDoc} selected={selectedLayer} onSelect={setLayerId} commit={commit} />
          <p className="ink-help">Text and blocking objects sit above the ink. Use the hand to pan and 0 to fit.</p>
        </div>
      </div>
      <footer>
        {saveState.phase === 'error' && <p role="alert">{saveState.error}</p>}
        {pad ? <>
          <p>{pixelWidth} × {pixelHeight} PNG · Layers stay in this browser</p>
          <div>
            <button className="primary" onClick={() => void savePicture(false)} disabled={exporting || !hydrated || !assetName.trim() || !onPictureSaved}><Save size={16} />Save to Assets</button>
            <button className="secondary" title="Download PNG" aria-label="Download PNG" disabled={exporting || !hydrated} onClick={() => void savePicture(true)}><Download size={16} /></button>
          </div>
        </> : <button className="secondary" onClick={() => setLayersOpen(false)}>Back to image settings</button>}
      </footer>
    </aside> : <aside className="shot-inspector sketch-inspector">
      <header><p className="eyebrow">Generate image</p><h2>{assetDraft?.destination === 'authority' ? 'Build a reference revision' : assetDraft ? 'Build a reusable visual asset' : 'Turn blocking into a frame'}</h2><span>{assetDraft?.destination === 'authority' ? 'Same canvas and image engines · protected revision history' : assetDraft ? 'Same canvas and image engines · saved to Assets' : 'Shot context is included automatically'}</span></header>
      <div className="inspector-scroll">
        {selectedObject && <BlockingInspector item={selectedObject} references={references} posePresets={posePresets} onChange={updateBlockingObject} onDuplicate={() => duplicateBlockingObject(selectedObject)} onDelete={() => deleteBlockingObject(selectedObject.id)} onSavePose={async (name, joints) => { const savedPose = await studioApi.createPosePreset(name, joints); setPosePresets(current => [...current, savedPose].sort((a, b) => a.name.localeCompare(b.name))) }} onDeletePose={async id => { await studioApi.deletePosePreset(id); setPosePresets(current => current.filter(item => item.id !== id)) }} />}
        {assetDraft && <label className="prompt-brief"><span>{assetDraft.destination === 'authority' ? 'Revision name' : 'Asset name'}</span><input aria-label={assetDraft.destination === 'authority' ? 'Revision name' : 'Asset name'} value={assetName} maxLength={120} onChange={event => setAssetName(event.target.value)} /></label>}
        <label className="prompt-brief"><span>Creative brief</span><textarea aria-label="Creative brief" value={prompt} onChange={event => setPrompt(event.target.value)} /></label>
        {assetDraft?.revisionSource && <section className="revision-source-card" aria-label="Selected revision source"><div>{assetDraft.revisionSource.imageUrl ? <img src={assetDraft.revisionSource.imageUrl} alt="" /> : <Artwork variant={assetDraft.revisionSource.visualVariant} muted />}</div><span><small>Selected reference source</small><strong>{assetDraft.revisionSource.label} · v{assetDraft.revisionSource.version}</strong><p>{assetDraft.revisionSource.imageAssetId ? 'Its approved image is sent directly to the selected image-edit provider.' : 'No approved image is attached; its exact identity and locked constraint drive text generation.'}</p></span><BadgeCheck size={17} /></section>}
        {!assetDraft && <button className="prompt-helper" onClick={() => setPrompt(buildPrompt(shot, references))}><Sparkles size={16} /><span><strong>Build from shot intent</strong><small>Camera, action, references, constraints</small></span></button>}
        {assetDraft && !pad && <section className="asset-reference-picker"><div className="route-heading"><span>Visual references</span><small>{selectedReferenceIds.length}/{referenceLimit} selected</small></div><p>{assetDraft.revisionSource?.imageAssetId ? 'The selected revision is already the visual base. Add only references that control a specific detail.' : assetDraft.revisionSource ? 'This reference has text context but no source image. References can establish its first visual identity.' : 'Choose exact people, places, wardrobe, props, or styles. Then tell Framewright what each image controls.'} {route === 'fast' ? selectedReferenceIds.length > 0 ? `Fast Draft sends ${selectedReferenceIds.length} assigned reference${selectedReferenceIds.length === 1 ? '' : 's'} to the active ComfyUI workflow.` : 'No references is fine for a text-led draft.' : 'Precision mode accepts up to eight assigned references.'}</p><div className="asset-reference-grid">{assetDraft.references.filter(reference => reference.assetId !== assetDraft.revisionSource?.imageAssetId).map(reference => { const selectedIndex = selectedReferenceIds.indexOf(reference.assetId); const selected = selectedIndex >= 0; return <button type="button" key={reference.id} aria-pressed={selected} disabled={!selected && selectedReferenceIds.length >= referenceLimit} className={selected ? 'selected' : ''} onClick={() => { setSelectedReferenceIds(current => current.includes(reference.assetId) ? current.filter(id => id !== reference.assetId) : [...current, reference.assetId]); if (!selected) setReferenceDirections(current => ({ ...current, [reference.assetId]: current[reference.assetId] ?? { role: 'General visual reference', note: '' } })) }}><img src={reference.imageUrl} alt="" /><span><strong>{reference.label}</strong><small>{reference.source} · {reference.detail}</small></span>{selected && <em className="reference-order" aria-label={`Reference image ${selectedIndex + 1}`}>{selectedIndex + 1}</em>}</button>})}</div>{selectedReferenceIds.length > 0 && <div className="reference-assignments"><div><strong>What each reference controls</strong><small>This prevents accidental face, pose, and background blending.</small></div>{selectedReferenceIds.map(id => { const reference = assetDraft.references.find(item => item.assetId === id); const direction = referenceDirections[id] ?? { role: 'General visual reference', note: '' }; return <div className="reference-assignment" key={id}><span>{reference?.label ?? 'Selected image'}</span><select aria-label={`${reference?.label ?? 'Reference'} controls`} value={direction.role} onChange={event => setReferenceDirections(current => ({ ...current, [id]: { ...direction, role: event.target.value } }))}><option>General visual reference</option><option>Identity / face</option><option>Wardrobe / costume</option><option>Shape / silhouette</option><option>Material / finish</option><option>Style / palette</option><option>Location / architecture</option><option>Composition only</option></select><input aria-label={`${reference?.label ?? 'Reference'} direction`} value={direction.note} placeholder="Optional detail, e.g. right-side sleeve only" onChange={event => setReferenceDirections(current => ({ ...current, [id]: { ...direction, note: event.target.value } }))} /></div>})}</div>}</section>}
        <section className="route-section"><div className="route-heading"><span>{purpose === 'Final' ? 'Production route' : 'Choose image route'}</span><small>One click to generate</small></div>
          <button className={`route-card ${route === 'fast' ? 'active' : ''}`} aria-pressed={route === 'fast'} disabled={purpose === 'Final'} title={purpose === 'Final' ? 'Production finals use the precision route.' : undefined} onClick={() => { setRoute('fast'); setSelectedReferenceIds(current => current.slice(0, 3)) }}>
            <i><Cpu size={18} /></i><span><strong>Fast Draft</strong><small>{fastWorkflowLabel}</small><em><Gauge size={13} />Fast composition loop</em></span>{route === 'fast' && <BadgeCheck size={18} />}
          </button>
          <button className={`route-card precision ${route === 'precision' ? 'active' : ''}`} aria-pressed={route === 'precision'} onClick={() => setRoute('precision')}>
            <i><Cloud size={18} /></i><span><strong>Precision image</strong><small>{usesComposition || selectedReferenceIds.length ? 'High-fidelity image-guided pass' : 'High-fidelity text-to-image pass'}</small><em><Sparkles size={13} />Codex or direct OpenAI API</em></span>{route === 'precision' && <BadgeCheck size={18} />}
          </button>
          {route === 'precision' && <div className="adapter-picker asset-precision-picker" role="radiogroup" aria-label="Precision image engine">{precisionAdapters.map(item => <button type="button" role="radio" aria-checked={precisionAdapterId === item.id} key={item.id} className={precisionAdapterId === item.id ? 'selected' : ''} onClick={() => { setPrecisionAdapterId(item.id); setRouteError(undefined) }}><i>{item.id === 'codex-imagegen' ? <Cpu size={17} /> : <Sparkles size={17} />}</i><span><strong>{item.name}{item.id === 'openai-gpt-image' && <em className="preview-tag">Preview</em>}</strong><small>{item.id === 'codex-imagegen' ? 'Uses your Codex ChatGPT login · no OpenAI API key' : 'Direct OpenAI API · requires a project API key'}</small></span><em className={item.canDispatch ? 'ready' : 'protected'}>{item.canDispatch ? 'Ready' : 'Setup'}</em></button>)}</div>}
        </section>
        <section className="packet-preview"><div><LockKeyhole size={15} /><span><strong>Context ready</strong><small>{assetDraft ? `${selectedReferenceIds.length} visual references selected` : `${references.length} references + ${shot.constraints.length} locked rules included`}</small></span></div><p>{assetDraft?.destination === 'authority' ? 'The result is saved to Assets and added as the new top reference revision.' : assetDraft ? 'The result returns to the asset library. No shot or approval is changed.' : 'Your sketch, shot intent, camera, references, and rules travel automatically.'}</p></section>
      </div>
      <footer className="sketch-submit">
        {selectedEngine && !selectedEngine.canDispatch
          ? <p className="sketch-submit-blocked"><CircleAlert size={14} /><span><strong>{selectedEngine.name} isn't set up yet</strong>{selectedEngine.detail} Your sketch and prompt are kept.</span></p>
          : <p><FileCheck2 size={14} /><span><strong>Ready to generate</strong>{assetDraft?.destination === 'authority' ? 'The result is saved to Assets and added as a new protected reference revision.' : assetDraft ? 'The result is saved to Assets for future shots and references.' : 'Framewright includes the shot, references, rules, and selected image route automatically.'}</span></p>}
        {assetGenerating && <div className="music-generation-progress" role="status"><WandSparkles /><span><strong>Generating {assetName}</strong><small>{assetElapsed}s · This may take a few minutes; you can leave the node graph closed.</small></span></div>}
        {routeError && <p className="route-error" role="alert"><CircleAlert size={14} /><span><strong>Generation couldn't start</strong>{routeError}</span></p>}
        <button className="primary" onClick={() => void prepareRoute()} disabled={!saved || !prompt.trim() || (assetDraft ? !assetName.trim() : false) || preparing || dispatching}><WandSparkles size={17} />{preparing || dispatching ? 'Starting generation…' : !saved ? 'Waiting for sketch save…' : assetDraft?.destination === 'authority' ? route === 'fast' ? 'Generate revision in ComfyUI' : `Generate revision with ${selectedPrecisionAdapter?.name ?? 'precision image'}` : assetDraft ? route === 'fast' ? 'Generate asset in ComfyUI' : `Generate asset with ${selectedPrecisionAdapter?.name ?? 'precision image'}` : route === 'fast' ? 'Generate draft in ComfyUI' : `Generate draft with ${selectedPrecisionAdapter?.name ?? 'precision image'}`}</button>
        <button className="secondary" onClick={onOpenFrame}>{assetDraft?.destination === 'authority' ? 'Return to reference' : assetDraft ? 'Return to asset library' : 'Return to current frame'}</button>
      </footer>
    </aside>}
  </main>
}
