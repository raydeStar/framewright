import { lazy, Suspense, useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { Archive, ArrowLeft, Bone, Box, Check, Download, Layers3, LoaderCircle, LockKeyhole, Ruler, TriangleAlert, Upload } from 'lucide-react'
import { studioApi } from '../api'
import { geometryBudget } from '../modelBudget'
import { DirectorModeButton, type AssetDirectorControls } from './AssetDirectorMode'
import AssetNotesPanel from './AssetNotesPanel'
import ReviewDecisionPanel from './ReviewDecisionPanel'
import ReferenceLink from './ReferenceLink'
import ReferenceOverlay from './ReferenceOverlay'
import RevisionTime from './RevisionTime'
import { useAssetDirectorView } from './useAssetDirectorView'
import type { KeptCamera } from '../inspectionCamera'
import { openingLook, type SurfaceLook } from '../surfaceChannels'
import type { AssetSummary, ModelProfileSummary, ModelTriangleBudget, RigPoseSummary } from '../types'

// three.js only loads when an artist actually opens a model, so the ordinary
// image and audio workflows keep their current start-up cost.
const ModelViewer = lazy(() => import('./ModelViewer'))
// Only a model worth reducing ever opens this, and it pulls its own
// evidence images, so it loads with the model rather than with the app.
const ModelPreparation = lazy(() => import('./ModelPreparation'))

/**
 * The isolated inspection surface for one model: its revision stack, the
 * geometry itself, the numbers measured from the stored bytes, and the library
 * organisation that can be edited without touching any of those facts.
 */
export default function ModelInspectionWorkspace({ asset, onBack, backLabel = 'Asset library', onError, onChanged, library, onOpenAsset, stepper, revisionSignal, ...director }: AssetDirectorControls & {
  asset: AssetSummary
  onBack: () => void
  /** The whole library, for the reference image and its picker. */
  library?: AssetSummary[]
  /** Opens another asset in its own view, such as the reference image. */
  onOpenAsset?: (assetId: string) => void
  /** Previous and next through the list this model was opened from. */
  stepper?: ReactNode
  /** Bumped when the server says this model's stack changed, so the revision list catches up. */
  revisionSignal?: number
  /** Where the back button goes, in words: the library, or quick review when opened from there. */
  backLabel?: string
  onError: (message: string) => void
  onChanged?: (message: string) => void
}) {
  const [revisions, setRevisions] = useState<AssetSummary[]>([asset])
  const [activeId, setActiveId] = useState(asset.id)
  const [profile, setProfile] = useState<ModelProfileSummary>()
  const [failure, setFailure] = useState<string>()
  const [busy, setBusy] = useState(false)
  const [name, setName] = useState(asset.displayName)
  const [tagText, setTagText] = useState(asset.tags.join(', '))
  const [notes, setNotes] = useState(asset.notes)
  const revisionFile = useRef<HTMLInputElement>(null)
  const [pose, setPose] = useState<RigPoseSummary>()
  // The compiler's runtime budget for this revision: undefined while asking,
  // null when it could not be asked. Read by Geometry and by preparation.
  const [budget, setBudget] = useState<ModelTriangleBudget | null>()
  const [exportClips, setExportClips] = useState<string[]>([])
  // Where the inspection camera is, read when a note is written, and where to
  // send it when a note written from a view is opened again.
  const orbit = useRef<{ yaw: number; pitch: number } | undefined>(undefined)
  const [goTo, setGoTo] = useState<{ yaw: number; pitch: number }>()
  // The inspection camera as the last revision left it. The viewer is rebuilt
  // for every revision, so it is held here: flipping between v1 and v2 to
  // compare a surface up close must not lose the zoom and angle each time.
  const keptCamera = useRef<KeptCamera | undefined>(undefined)
  // And how the surface was being looked at -- paint, wireframe, channel --
  // so v1 against v2 on the Normal channel stays on the Normal channel.
  const keptLook = useRef<SurfaceLook>(openingLook())
  const [exporting, setExporting] = useState(false)
  // The reference image, when it is laid over this page. The page underneath
  // stays as it is, so closing it is back on the same revision and camera.
  const [viewingReference, setViewingReference] = useState<string>()
  const referenceShown = viewingReference ? library?.find(item => item.id === viewingReference) : undefined

  const active = revisions.find(item => item.id === activeId) ?? asset
  const current = revisions.find(item => item.isCurrentRevision) ?? revisions[0]
  // The stack the model on screen belongs to, which is not always the one
  // selected: the old model stays up for a moment after the choice changes.
  // A family only exists once there is a second revision, so a lone model is
  // a stack of its own.
  const shownStack = profile && (revisions.find(item => item.id === profile.assetId)?.revisionFamilyId ?? profile.assetId)
  useAssetDirectorView(active, director)

  // The library hands down a fresh asset object on every refresh. Keying the
  // reset on its identity would throw the artist back to the revision they
  // opened with each time they saved something, so only a genuinely different
  // asset resets the selection.
  const opened = useRef(asset)
  opened.current = asset
  const loadRevisions = useCallback(async () => {
    try {
      const stack = await studioApi.assetRevisions(opened.current.id)
      setRevisions(stack.length > 0 ? stack : [opened.current])
    } catch { setRevisions([opened.current]) }
  }, [])

  useEffect(() => { setActiveId(asset.id); void loadRevisions() }, [asset.id, loadRevisions])
  // A revision that arrives while the model is open joins the stack on screen.
  useEffect(() => { if (revisionSignal) void loadRevisions() }, [revisionSignal, loadRevisions])
  // The form follows the artist's choice of revision, not every refresh of the
  // revision list. Reacting to the list itself would wipe whatever they were
  // part-way through typing the moment a reload landed.
  useEffect(() => {
    const revision = revisions.find(item => item.id === activeId)
    if (!revision) return
    setName(revision.displayName); setTagText(revision.tags.join(', ')); setNotes(revision.notes)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [activeId])

  // A model being looked at has already been fetched to be drawn, so making
  // its thumbnail here costs a cached read rather than a download. Rendering
  // every card in the library speculatively was the other option, and it put
  // a hundred and thirty-nine megabytes of geometry ahead of everything the
  // artist was actually waiting for.
  useEffect(() => {
    let live = true
    void (async () => {
      const existing = await studioApi.assetPosters().catch(() => [] as string[])
      if (!live || existing.includes(activeId)) return
      const revision = revisions.find(item => item.id === activeId) ?? asset
      const { renderModelPoster } = await import('./modelPoster')
      await renderModelPoster(activeId, revision.contentUrl, revision.bytes)
    })()
    return () => { live = false }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [activeId])

  useEffect(() => {
    let live = true
    // A pose belongs to the revision it was calculated from, so switching
    // revisions drops it rather than showing one model's bones against
    // another's mesh. A view asked for from a note is dropped for the same
    // reason: replayed onto the next revision it would turn the camera the
    // reviewer has since moved, which is the camera that is kept.
    setProfile(undefined); setFailure(undefined); setPose(undefined); setExportClips([]); setGoTo(undefined)
    studioApi.modelProfile(activeId)
      .then(loaded => { if (live) {
        setProfile(loaded)
        setExportClips((loaded.clips ?? []).filter(clip => clip.supported).map(clip => clip.name))
      } })
      .catch(reason => { if (live) setFailure(reason instanceof Error ? reason.message : 'This model could not be inspected.') })
    return () => { live = false }
  }, [activeId])

  // Asked alongside the profile rather than after it: the server measures the
  // same stored bytes, and the answer takes about a second either way.
  useEffect(() => {
    let live = true
    setBudget(undefined)
    studioApi.modelTriangleBudget(activeId)
      .then(answer => { if (live) setBudget(answer) })
      .catch(() => { if (live) setBudget(null) })
    return () => { live = false }
  }, [activeId])

  const act = async (operation: () => Promise<string>) => {
    setBusy(true); setFailure(undefined)
    try { onChanged?.(await operation()) }
    catch (reason) { setFailure(reason instanceof Error ? reason.message : 'That change could not be saved.') }
    finally { setBusy(false) }
  }

  const saveDetails = () => act(async () => {
    const saved = await studioApi.updateAsset(active.id, {
      displayName: name.trim(), collectionId: active.collectionId, notes,
      tags: tagText.split(',').map(tag => tag.trim()).filter(Boolean),
    })
    await loadRevisions()
    return `${saved.displayName} details saved.`
  })

  const makeCurrent = () => act(async () => {
    const promoted = await studioApi.makeAssetRevisionCurrent(active.id)
    await loadRevisions()
    return `Revision ${promoted.revisionNumber ?? 1} is now the current model.`
  })

  const toggleArchive = () => act(async () => {
    const saved = active.isArchived ? await studioApi.restoreAsset(active.id) : await studioApi.archiveAsset(active.id)
    await loadRevisions()
    return saved.isArchived
      ? `${saved.displayName} archived. It stays resolvable for anything that cites it.`
      : `${saved.displayName} restored to the library.`
  })

  // A new revision is an ordinary validated import that is then added to this
  // stack, so a refused model never becomes a revision of anything.
  const addRevision = (files?: FileList | null) => {
    const file = files?.[0]
    if (!file) return
    void act(async () => {
      const imported = await studioApi.uploadModel(file)
      const added = await studioApi.addAssetRevision(asset.id, imported.id, `Imported ${file.name}`, 'Imported')
      await loadRevisions()
      setActiveId(added.id)
      return `Revision ${added.revisionNumber ?? 2} added. The earlier revision is untouched.`
    })
  }

  const metres = (value: number) => `${value.toFixed(value < 10 ? 2 : 1)} m`

  const rig = profile?.rig
  // One documented pose, so the same press gives the same numbers every time
  // and an artist can see plainly that the skeleton really drives the mesh.
  const testPose = () => act(async () => {
    const posed = await studioApi.rigPose(activeId, [{ bone: 'LeftUpperArm', rotation: [0, 0, 1.5708] }])
    setPose(posed)
    return 'Test pose applied to the skeleton. Nothing was saved.'
  })

  const supportedClips = (profile?.clips ?? []).filter(clip => clip.supported)
  const budgetLine = profile ? geometryBudget(budget, profile.triangleCount) : null
  const exportModel = async () => {
    setExporting(true); setFailure(undefined)
    try {
      const query = new URLSearchParams()
      for (const clip of exportClips) query.append('clip', clip)
      const response = await fetch(`/api/assets/${activeId}/animation-export?${query}`)
      if (!response.ok) {
        const detail = await response.text()
        throw new Error(detail || `Export failed (${response.status}).`)
      }
      const blob = await response.blob()
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = `${active.displayName.replace(/[^a-z0-9._-]+/gi, '-') || 'model'}-${exportClips.length ? 'animated' : 'rest-pose'}.glb`
      document.body.appendChild(link)
      link.click()
      link.remove()
      setTimeout(() => URL.revokeObjectURL(url), 60_000)
    } catch (reason) {
      setFailure(reason instanceof Error ? reason.message : 'The model could not be exported.')
    } finally { setExporting(false) }
  }

  return <main className={`workspace model-workspace${director.directorMode ? ' director-mode' : ''}`} data-testid="model-workspace">
    <header className="model-header">
      <button className="secondary compact" onClick={onBack}><ArrowLeft size={16} />{backLabel}</button>
      <div><p className="eyebrow">Model inspection</p><h1>{active.displayName}</h1></div>
      {stepper}
      <span className="model-format"><Box size={15} />{profile?.container ?? 'GLB'}</span>
      <DirectorModeButton active={director.directorMode} onClick={() => director.onDirectorMode(!director.directorMode)} />
    </header>

    {failure && <p className="asset-error" role="alert" data-testid="model-failure">{failure}</p>}

    <div className="model-layout">
      <section className="model-stage-shell">
        {profile
          // The same boxes the 3D view fills, so nothing below them moves when it arrives.
          ? <Suspense fallback={<div className="model-viewer waiting">
              <div className="model-stage asset-loading"><LoaderCircle className="spin" /><span>Opening the 3D view…</span></div>
              <div className="model-viewer-bar" />
              <p className="model-viewer-orbit">&nbsp;</p>
            </div>}>
              <ModelViewer
                key={profile.assetId}
                contentUrl={profile.contentUrl}
                label={profile.displayName}
                dimensions={[profile.dimensions[0], profile.dimensions[1], profile.dimensions[2]]}
                supportedClipNames={supportedClips.map(clip => clip.name)}
                onError={message => { setFailure(message); onError(message) }}
                onOrbit={(yaw, pitch) => { orbit.current = { yaw, pitch } }}
                goTo={goTo}
                stack={shownStack}
                kept={keptCamera}
                look={keptLook}
              />
            </Suspense>
          : !failure && <div className="asset-loading"><LoaderCircle className="spin" /><span>Measuring the model…</span></div>}
      </section>

      <aside className="model-inspector" aria-label="Model details">
        <section data-testid="model-revisions">
          <h2><Layers3 size={15} />Revisions</h2>
          <ul className="model-revision-stack">
            {revisions.map(revision => <li key={revision.id}>
              <button
                type="button"
                className={revision.id === activeId ? 'active' : ''}
                aria-pressed={revision.id === activeId}
                onClick={() => setActiveId(revision.id)}
              >
                <strong>v{revision.revisionNumber ?? 1}</strong>
                <small>{revision.isCurrentRevision ? 'Current' : 'Earlier'} · {revision.revisionEngine || revision.source}{revision.isArchived ? ' · archived' : ''}</small>
                {/* Last, so the button still reads "v2 Current · ..." first; drawn top right. */}
                <RevisionTime at={revision.createdAt} />
              </button>
            </li>)}
          </ul>
          {active.revisionPrompt && <p className="model-note" data-testid="model-revision-note">{active.revisionPrompt}</p>}
          <div className="model-revision-actions">
            <input ref={revisionFile} className="sr-only" type="file" accept=".glb,model/gltf-binary" onChange={event => { addRevision(event.target.files); event.target.value = '' }} />
            <button type="button" disabled={busy} onClick={() => revisionFile.current?.click()}><Upload size={15} />Add revision</button>
            {active.id !== current?.id && <button type="button" className="primary compact" disabled={busy} onClick={() => void makeCurrent()}><Check size={15} />Make current</button>}
          </div>
          <p className="model-note">A new revision never overwrites an earlier one. Every revision keeps its own file, measurements, and materials.</p>
        </section>

        {library && onOpenAsset && <ReferenceLink asset={active} library={library} onOpen={setViewingReference}
          onChanged={async updated => {
            await loadRevisions()
            onChanged?.(updated.referenceAssetId ? `${updated.displayName} is linked to its reference image.` : `${updated.displayName} has no reference image now.`)
          }} />}
        <ReviewDecisionPanel asset={active} onDecided={async (_, message) => { await loadRevisions(); onChanged?.(message) }} />
        <AssetNotesPanel assetId={active.id}
          capture={() => orbit.current ? { viewYaw: orbit.current.yaw, viewPitch: orbit.current.pitch } : undefined}
          attachLabel="Attach to this view"
          onFocus={note => { if (note.viewYaw != null && note.viewPitch != null) setGoTo({ yaw: note.viewYaw, pitch: note.viewPitch }) }} />

        {profile && <>
          <section data-testid="model-animation-export">
            <h2><Download size={15} />Export GLB</h2>
            <p className="model-note">Choose the animations to include. The geometry, rig, textures, and this library revision stay unchanged.</p>
            {supportedClips.length > 0 ? <>
              <div className="model-export-shortcuts">
                <button type="button" onClick={() => setExportClips(supportedClips.map(clip => clip.name))}>All</button>
                <button type="button" onClick={() => setExportClips([])}>None</button>
              </div>
              <div className="model-export-clips">
                {supportedClips.map(clip => <label key={clip.name}>
                  <input type="checkbox" checked={exportClips.includes(clip.name)}
                    onChange={event => setExportClips(current => event.target.checked
                      ? [...current, clip.name] : current.filter(name => name !== clip.name))} />
                  <span>{clip.name.replaceAll('_', ' ')} <small>{clip.duration.toFixed(1)}s</small></span>
                </label>)}
              </div>
            </> : <p className="model-note">This revision has no supported animation clips. Export a rest-pose model.</p>}
            {(profile.clips ?? []).filter(clip => !clip.supported).map(clip =>
              <p className="model-note" key={clip.name}>{clip.name} cannot be exported here: {clip.findings.join('; ')}</p>)}
            <button type="button" className="primary compact" data-testid="model-export-button"
              disabled={exporting} onClick={() => void exportModel()}>
              <Download size={15} />{exporting ? 'Exporting…' : `Download GLB · ${exportClips.length} ${exportClips.length === 1 ? 'clip' : 'clips'}`}
            </button>
          </section>
          <section data-testid="model-dimensions">
            <h2><Ruler size={15} />Dimensions</h2>
            <dl>
              <div><dt>Width (X)</dt><dd>{metres(profile.dimensions[0])}</dd></div>
              <div><dt>Height (Y)</dt><dd>{metres(profile.dimensions[1])}</dd></div>
              <div><dt>Depth (Z)</dt><dd>{metres(profile.dimensions[2])}</dd></div>
            </dl>
            <p className="model-note">Scene space, +Y up, metres. Measured from the stored file, not from the view.</p>
            <p className="model-bounds">min ({profile.boundsMin.map(value => value.toFixed(2)).join(', ')}) · max ({profile.boundsMax.map(value => value.toFixed(2)).join(', ')})</p>
          </section>

          <Suspense fallback={null}>
            <ModelPreparation
              asset={active}
              profile={profile}
              budget={budget}
              onQueued={message => onChanged?.(message)}
              onDecided={message => { onChanged?.(message); void loadRevisions() }}
            />
          </Suspense>

          <section data-testid="model-statistics">
            <h2>Geometry</h2>
            <dl>
              <div><dt>Vertices</dt><dd>{profile.vertexCount.toLocaleString()}</dd></div>
              {/* The compiler's budget beside the count, so "is this heavy?" is
                  answered where the number is read. Over it is worth noticing,
                  not an error: a reviewed master is often meant to be dense. */}
              <div data-testid="model-triangles" data-over-budget={budgetLine?.over ? 'true' : 'false'}>
                <dt>Triangles</dt>
                <dd>
                  {profile.triangleCount.toLocaleString()}
                  {budgetLine && <span className="model-budget-inline" data-testid="model-triangle-budget"
                    title={budget?.summary ?? undefined}> · {budgetLine.text}</span>}
                </dd>
              </div>
              <div><dt>Meshes</dt><dd>{profile.meshCount.toLocaleString()}</dd></div>
              <div><dt>Nodes</dt><dd>{profile.nodeCount.toLocaleString()}</dd></div>
              <div><dt>File</dt><dd>{(profile.bytes / 1024).toFixed(0)} KB</dd></div>
              <div><dt>Embedded textures</dt><dd>{profile.imageCount === 0 ? 'None' : `${profile.imageCount} · ${(profile.embeddedTextureBytes / 1024).toFixed(0)} KB`}</dd></div>
            </dl>
            {budgetLine?.over && <p className="model-note model-over-budget" data-testid="model-over-budget">
              Over its runtime budget. Prepare for runtime can make a lighter revision beside this one;
              this revision stays as it is.
            </p>}
          </section>

          <section data-testid="model-materials">
            <h2>Materials</h2>
            {profile.materials.length === 0 && <p className="model-note">This model declares no materials.</p>}
            <ul>{profile.materials.map(material => <li key={material.name}>
              <strong>{material.name}</strong>
              <small>
                {material.textured ? 'Textured' : 'Untextured'}
                {' · '}
                {material.transmission > 0
                  ? `transmits ${Math.round(material.transmission * 100)}%`
                  : material.alphaMode.toLowerCase()}
                {' · '}
                {material.doubleSided ? 'double sided' : 'single sided'}
              </small>
            </li>)}</ul>
          </section>
        </>}

        {rig && <section data-testid="model-rig">
          <h2><Bone size={15} />Rig</h2>
          {!rig.hasSkeleton
            ? <p className="model-note" data-testid="model-rig-state">
                Static prop: no skeleton. Props do not need one, and this is not a fault.
              </p>
            : <>
                <p className="model-rig-state" data-testid="model-rig-state" data-ready={rig.animationReady ? 'true' : 'false'}>
                  {rig.animationReady
                    ? `Animation-ready · ${rig.profileName}`
                    : `Not animation-ready · ${rig.profileName}`}
                </p>
                <dl>
                  <div><dt>Bones</dt><dd>{rig.boneCount}</dd></div>
                  <div><dt>Skinned vertices</dt><dd>{rig.skinnedVertexCount.toLocaleString()}</dd></div>
                  <div><dt>Rest transforms</dt><dd>{rig.transformsFinite ? 'Finite' : 'Not finite'}</dd></div>
                  <div><dt>Bind pose</dt><dd>{rig.bindPoseValid ? 'Valid' : 'Not confirmed'}</dd></div>
                  <div><dt>Skin weights</dt><dd>{rig.skinWeightsValid ? `Valid · ${rig.skinWeightsChecked.toLocaleString()} checked` : 'Not valid'}</dd></div>
                </dl>
                {rig.findings.length > 0 && <ul className="model-rig-findings" data-testid="model-rig-findings">
                  {rig.findings.map(finding => <li key={finding}><TriangleAlert size={14} />{finding}</li>)}
                </ul>}
                <ul className="model-rig-bones" data-testid="model-rig-bones">
                  {rig.bones.slice(0, 40).map(bone => <li key={bone.name} style={{ paddingLeft: `${bone.depth * 10}px` }}>
                    <strong>{bone.name}</strong>
                    <small>
                      {bone.parent ? `under ${bone.parent}` : 'root'} · rest ({bone.restWorldPosition.map(value => value.toFixed(2)).join(', ')})
                      {pose ? ` · posed (${(pose.joints.find(joint => joint.bone === bone.name)?.position ?? bone.restWorldPosition).map(value => value.toFixed(2)).join(', ')})` : ''}
                    </small>
                  </li>)}
                </ul>
                <div className="model-rig-actions">
                  <button type="button" data-testid="model-rig-pose" disabled={busy || !rig.animationReady} onClick={() => void testPose()}>
                    Test pose
                  </button>
                  {pose && <button type="button" onClick={() => setPose(undefined)}>Back to rest</button>}
                </div>
                <p className="model-note">
                  {rig.animationReady
                    ? 'A test pose is calculated from the stored file and saved nowhere. The model on screen is unchanged.'
                    : 'This rig is not posed until every check passes. Bones named something else are an unknown skeleton, not a nearly-humanoid one.'}
                </p>
              </>}
        </section>}

        <section data-testid="model-library">
          <h2>Library</h2>
          <label>Name<input value={name} maxLength={120} onChange={event => setName(event.target.value)} /></label>
          <label>Tags <small>comma separated</small><input value={tagText} onChange={event => setTagText(event.target.value)} placeholder="set-dressing, exterior" /></label>
          <label>Notes<textarea value={notes} maxLength={2000} onChange={event => setNotes(event.target.value)} placeholder="Provenance, licensing, or continuity notes" /></label>
          <button type="button" className="primary compact" disabled={busy || !name.trim()} onClick={() => void saveDetails()}>{busy ? 'Saving…' : 'Save details'}</button>
          <button type="button" className="asset-archive" disabled={busy} onClick={() => void toggleArchive()}>
            <Archive size={15} />{active.isArchived ? 'Restore to library' : 'Archive model'}
          </button>
          <p className="model-note">Archiving hides a model from the library without deleting it. Anything that already cites this revision keeps resolving.</p>
        </section>

        {profile && <section data-testid="model-support">
          <h2><LockKeyhole size={15} />Provenance and supported subset</h2>
          <dl>
            <div><dt>Source</dt><dd>{active.source}</dd></div>
            <div><dt>Original file</dt><dd>{active.originalFileName}</dd></div>
          </dl>
          <p className="model-note">
            glTF {profile.specificationVersion} in a self-contained GLB. Accepted up to {(profile.limits.maxBytes / (1024 * 1024)).toFixed(0)} MB,
            {' '}{profile.limits.maxVertices.toLocaleString()} vertices and {profile.limits.maxTriangles.toLocaleString()} triangles.
            {profile.limits.supportedRequiredExtensions.length === 0
              ? ' No required glTF extensions are supported yet.'
              : ` Supported required extensions: ${profile.limits.supportedRequiredExtensions.join(', ')}.`}
          </p>
          <p className="model-hash">sha256 {profile.contentHash.slice(0, 16)}…</p>
        </section>}
      </aside>
    </div>
    {referenceShown && onOpenAsset && <ReferenceOverlay image={referenceShown} modelName={active.displayName}
      onClose={() => setViewingReference(undefined)}
      onOpenPage={() => { setViewingReference(undefined); onOpenAsset(referenceShown.id) }} />}
  </main>
}
