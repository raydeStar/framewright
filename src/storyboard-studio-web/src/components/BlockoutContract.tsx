import { useEffect, useState } from 'react'
import { studioApi } from '../api'
import { describeBlockingObject, describeEngineLoad, describeExistingRender, describePlacement, describeSceneStill, describeStartDraft, describeStillAge, pickEngine } from '../sceneBlocking'
import type { ReferenceSummary, SceneBlockingContractSummary, SceneBlockoutRenderPlanSummary, SceneShotBindingSummary } from '../types'

/**
 * What a render from one of this shot's scene stills tells the generator
 * about the still's objects, and Render from blockout itself. The service
 * works the words out from the still's frozen scene and camera, so they only
 * read: changing them means changing the scene and rendering a new still. The
 * engine choice shows what each engine would receive before anything is
 * prepared. When a draft of this shot came from another still of the same
 * scene, the still can be rendered as an end to match it: that draft goes
 * first, ahead of every reference. It shows nothing for a shot with no scene
 * still.
 */
export default function BlockoutContract({ shotId, shotVersion, references, onQueued, onOpenScene }: {
  shotId: string; shotVersion: number; references: readonly ReferenceSummary[]
  onQueued: () => void; onOpenScene?: (sceneId: string) => void
}) {
  const [stills, setStills] = useState<SceneShotBindingSummary[]>([])
  // The newest still, unless the artist chose another of this shot's stills.
  const [picked, setPicked] = useState<string>()
  const selectedId = picked && stills.some(still => still.id === picked) ? picked : stills[0]?.id
  const [contract, setContract] = useState<SceneBlockingContractSummary>()
  const [plan, setPlan] = useState<SceneBlockoutRenderPlanSummary>()
  const [chosenEngine, setChosenEngine] = useState<string>()
  // A start draft to match, chosen for the still shown; none by default.
  const [match, setMatch] = useState<{ bindingId: string; candidateId: string }>()
  const startId = match && match.bindingId === selectedId ? match.candidateId : undefined
  const [rendering, setRendering] = useState(false)
  const [queued, setQueued] = useState<string>()
  const [renderError, setRenderError] = useState<string>()
  const [error, setError] = useState<string>()

  useEffect(() => {
    let current = true
    studioApi.shotSceneStills(shotId)
      .then(rows => { if (!current) return; setStills(rows); setError(undefined) })
      .catch(reason => { if (current) setError(reason instanceof Error ? reason.message : 'The scene stills could not be loaded.') })
    return () => { current = false }
  }, [shotId, shotVersion])

  useEffect(() => {
    if (!selectedId) { setContract(undefined); return }
    let current = true
    setError(undefined)
    studioApi.sceneStillBlocking(selectedId)
      .then(result => { if (current) setContract(result) })
      .catch(reason => { if (current) { setContract(undefined); setError(reason instanceof Error ? reason.message : 'The blocking contract could not be worked out.') } })
    return () => { current = false }
  }, [selectedId])

  // Asked again when the shot moves on, so a scene saved since shows up.
  useEffect(() => {
    if (!selectedId) { setPlan(undefined); return }
    let current = true
    studioApi.sceneStillRenderPlan(selectedId, startId)
      .then(result => { if (current) setPlan(result) })
      .catch(reason => { if (current) { setPlan(undefined); setRenderError(reason instanceof Error ? reason.message : 'The engines could not be checked.') } })
    return () => { current = false }
  }, [selectedId, shotVersion, startId])

  if (stills.length === 0 && !error) return null
  const shown = contract?.bindingId === selectedId ? contract : undefined
  const shownPlan = plan?.bindingId === selectedId && (plan.startCandidateId ?? undefined) === startId ? plan : undefined
  const startDrafts = shownPlan?.startDrafts ?? []
  const start = startDrafts.find(item => item.candidateId === startId)
  const engine = shownPlan ? pickEngine(shownPlan.engines, chosenEngine) : undefined
  const load = engine ? describeEngineLoad(engine) : undefined
  const age = shownPlan ? describeStillAge(shownPlan) : undefined

  const render = async () => {
    if (!selectedId || !engine) return
    setRendering(true); setRenderError(undefined); setQueued(undefined)
    try {
      const prepared = await studioApi.renderFromBlockout(selectedId, { expectedShotVersion: shotVersion, adapterId: engine.adapterId, startCandidateId: startId })
      const existing = describeExistingRender(prepared.state, engine.name)
      if (existing) throw new Error(existing)
      const proof = await studioApi.generationPreflight(prepared.id, engine.adapterId)
      if (!proof.ready)
        throw new Error(proof.checks.filter(check => check.state === 'Block').map(check => check.detail).join(' ') || `${engine.name} did not pass its checks.`)
      await studioApi.dispatchManifest(prepared.id, prepared.manifestHash, engine.adapterId)
      setQueued(start ? `${engine.name} to match draft v${start.version}` : engine.name)
      onQueued()
    } catch (reason) {
      setRenderError(reason instanceof Error ? reason.message : 'The render could not be started.')
    } finally { setRendering(false) }
  }

  return <section className="inspector-section blockout-contract" data-testid="blockout-contract" aria-labelledby="blockout-contract-heading">
    <h3 id="blockout-contract-heading">What the generator will be told</h3>
    {stills.length > 1
      ? <label>Scene still<select aria-label="Scene still for the blocking contract" value={selectedId} onChange={event => { setPicked(event.target.value); setQueued(undefined); setRenderError(undefined) }}>
        {stills.map(still => <option key={still.id} value={still.id}>{describeSceneStill(still)}</option>)}
      </select></label>
      : stills[0] && <p className="blockout-source">From {describeSceneStill(stills[0])}</p>}
    {error && <p className="form-error" role="alert">{error}</p>}
    {shown && <>
      {shown.objects.length === 0
        ? <p className="inspector-empty">No object of the scene is in this still's frame, so there is nothing to place.</p>
        : <ol className="blockout-objects">
          {shown.objects.map(item => <li key={item.instanceId}>
            <strong>{item.name}</strong>
            <span>{describeBlockingObject(item, references)}</span>
            <small>{describePlacement(item)}</small>
          </li>)}
        </ol>}
      {shown.omitted.length > 0 && <p className="blockout-left-out">Left out: {shown.omitted.map(item => `${item.name} (${item.reason})`).join(', ')}</p>}
      {shown.grounds.length > 0 && <p className="blockout-left-out">Ground: {shown.grounds.join(', ')}</p>}
      {shown.contract && <details className="blockout-text">
        <summary>Exact words</summary>
        <pre aria-label="Blocking contract text">{shown.contract}</pre>
      </details>}
      <p className="inspector-footnote">Worked out from the still's saved scene and camera, so it is read-only. To change it, change the scene and render a new still.</p>
    </>}
    {shownPlan && engine && load && <div className="blockout-render" data-testid="blockout-render">
      {age && <div className="blockout-stale" role="note">
        <p>{age}</p>
        {onOpenScene && shownPlan.currentSceneVersion != null && <button type="button" className="secondary compact" onClick={() => onOpenScene(shownPlan.sceneId)}>Open the scene to render a new still</button>}
      </div>}
      {startDrafts.length > 0 && <div className="blockout-match" data-testid="blockout-match">
        <label>End to match<select aria-label="Start draft to match" value={startId ?? ''}
          onChange={event => { setMatch(event.target.value && selectedId ? { bindingId: selectedId, candidateId: event.target.value } : undefined); setQueued(undefined); setRenderError(undefined) }}>
          <option value="">None: render this still on its own</option>
          {startDrafts.map(item => <option key={item.candidateId} value={item.candidateId}>{describeStartDraft(item)}</option>)}
        </select></label>
        {start && <img src={start.assetUrl} alt={`Start draft v${start.version}`} />}
        <p className="inspector-footnote">{start
          ? `Draft v${start.version} goes first, ahead of every reference, so the end keeps its people, clothing, place, and light. This still decides where everyone stands and where the camera is.`
          : 'A draft from another still of this scene can be the start of a move: render this still to match it, then make a video from the pair.'}</p>
      </div>}
      <div className="blockout-engines" role="radiogroup" aria-label="Render engine">
        {shownPlan.engines.map(item => <button type="button" role="radio" key={item.adapterId} aria-checked={item.adapterId === engine.adapterId}
          className={item.adapterId === engine.adapterId ? 'selected' : ''}
          onClick={() => { setChosenEngine(item.adapterId); setQueued(undefined); setRenderError(undefined) }}>
          <strong>{item.name}</strong><small>{item.canDispatch ? 'Ready' : 'Needs setup'}</small>
        </button>)}
      </div>
      <p className="blockout-engine-load" data-testid="blockout-engine-load">{load.summary}</p>
      {load.textOnly.length > 0 && <ul className="blockout-text-only" aria-label="References sent as words only">
        {load.textOnly.map(line => <li key={line}>{line}</li>)}
      </ul>}
      {!engine.canDispatch && <p className="blockout-unavailable" role="note"><strong>{engine.name} is unavailable.</strong> {engine.detail}</p>}
      <button type="button" className="primary compact blockout-render-action" disabled={rendering || !engine.canDispatch} onClick={() => void render()}>
        {rendering ? 'Starting…' : start ? `Render end to match with ${engine.name}` : `Render from blockout with ${engine.name}`}
      </button>
      {queued && <p className="blockout-queued" role="status">Started with {queued}. The draft arrives as a new working version; this still and the earlier versions stay in history.{start ? ' When it arrives, Generate video offers Use blockout pair.' : ''}</p>}
      {renderError && <p className="form-error" role="alert">{renderError}</p>}
    </div>}
  </section>
}
