import { useEffect, useMemo, useRef, useState } from 'react'
import { Camera, CheckCircle2, LoaderCircle, RefreshCw, RotateCcw, RotateCw } from 'lucide-react'
import { ApiError, studioApi } from '../api'
import { azimuths, describeView, ringPoint, straightOn, tilts, turn, zooms } from '../newAngle'
import type { NewAngleView } from '../newAngle'
import type { AssetSummary, GenerationAdapterSummary, JobSummary, ShotSummary } from '../types'

const adapterId = 'comfyui-new-angle'

/**
 * New angle: this picture seen from somewhere else, as a draft on a shot.
 *
 * The artist sets the view on a small orbit around the subject (eight stops
 * of 45 degrees, four heights, three distances) and picks the shot the draft
 * belongs to: the shot this picture came from, or another, such as its
 * reverse. Nothing is sent until Generate, and Generate goes through the same
 * frozen packet and checks as every other draft. The picture itself is left
 * as it is. When the draft lands, the panel says on which shot; the studio's
 * own job toast announces it too, so the panel does not add a second one.
 */
export default function NewAnglePicture({ asset, shots: given, onQueued }: {
  asset: AssetSummary
  shots: ShotSummary[]
  /** The job, for the studio's job dock; the panel itself says it is queued. */
  onQueued: (job: JobSummary) => void
}) {
  const [engine, setEngine] = useState<GenerationAdapterSummary | null>()
  const [engineError, setEngineError] = useState<string>()
  const [attempt, setAttempt] = useState(0)
  const [view, setView] = useState<NewAngleView>(straightOn)
  // The shots as Framewright last showed them. A shot that changed since is
  // refused by the server, and Reload asks for them again.
  const [reloaded, setReloaded] = useState<ShotSummary[]>()
  const shots = reloaded ?? given
  const [stale, setStale] = useState(false)
  const origin = useMemo(() => shots.find(shot => shot.currentAssetId === asset.id), [asset.id, shots])
  const [shotId, setShotId] = useState(origin?.id ?? '')
  const [busy, setBusy] = useState(false)
  const [queued, setQueued] = useState<string>()
  const [done, setDone] = useState<string>()
  const [error, setError] = useState<string>()
  const following = useRef(true)
  const stops = useRef<HTMLDivElement>(null)
  useEffect(() => { following.current = true; return () => { following.current = false } }, [])
  useEffect(() => { setShotId(origin?.id ?? ''); setQueued(undefined); setDone(undefined); setError(undefined) }, [asset.id, origin?.id])

  useEffect(() => {
    let live = true
    setEngine(undefined); setEngineError(undefined)
    studioApi.generationAdapters()
      .then(items => { if (live) setEngine(items.find(item => item.id === adapterId) ?? null) })
      .catch(reason => { if (live) setEngineError(reason instanceof Error ? reason.message : 'Could not ask whether ComfyUI can make a new angle.') })
    return () => { live = false }
  }, [attempt])

  const shot = shots.find(item => item.id === shotId)
  const choose = (next: NewAngleView) => { setView(next); setError(undefined); setStale(false); setQueued(undefined); setDone(undefined) }
  // Arrow keys move the choice and the focus together, as in any radio group.
  const step = (by: 1 | -1) => {
    const next = turn(view, by)
    choose(next)
    stops.current?.querySelectorAll<HTMLButtonElement>('[role="radio"]')[next.rotate / 45]?.focus()
  }
  const reload = async () => {
    try { setReloaded((await studioApi.snapshot()).shots); setStale(false); setError(undefined) }
    catch (reason) { setError(reason instanceof Error ? reason.message : 'Could not reload the shots.') }
  }

  const generate = async () => {
    if (!shot) return
    setBusy(true); setError(undefined); setStale(false); setQueued(undefined); setDone(undefined)
    try {
      const prepared = await studioApi.newAngle(shot.id, { expectedShotVersion: shot.version, sourceAssetId: asset.id, ...view })
      if (prepared.state !== 'Prepared')
        throw new Error(`This view of this picture was already sent to ${shot.code}. Change the view to make another.`)
      const proof = await studioApi.generationPreflight(prepared.id, adapterId)
      if (!proof.ready)
        throw new Error(proof.checks.filter(check => check.state === 'Block').map(check => check.detail).join(' ') || 'ComfyUI did not pass its checks for a new angle.')
      const job = await studioApi.dispatchManifest(prepared.id, prepared.manifestHash, adapterId)
      const where = `${shot.code}${shot.title ? ` (${shot.title})` : ''}`
      setQueued(`New angle queued for ${where}: ${describeView(view)}.`)
      onQueued(job)
      void follow(job, shot.code)
    } catch (reason) {
      setStale(reason instanceof ApiError && reason.status === 409)
      setError(reason instanceof Error ? reason.message : 'The new angle could not be queued.')
    } finally { setBusy(false) }
  }

  const follow = async (job: JobSummary, code: string) => {
    let latest = job
    while (following.current && (latest.state === 'Queued' || latest.state === 'Running')) {
      await new Promise(resolve => window.setTimeout(resolve, 1000))
      try { latest = await studioApi.job(job.id) } catch { /* the next look may answer */ }
    }
    if (!following.current) return
    setQueued(undefined)
    if (latest.state === 'Completed') setDone(`New angle ready: it is the current draft on ${code}, waiting for review.`)
    else setError(latest.error ? `The new angle did not finish: ${latest.error}` : 'The new angle did not finish.')
  }

  const ready = engine?.canDispatch === true
  return <section className="new-angle-picture" data-testid="new-angle-picture" aria-labelledby="new-angle-heading">
    <h3 id="new-angle-heading">New angle</h3>
    <div className="new-angle-orbit">
      <svg viewBox="-60 -60 120 120" aria-hidden="true" className="new-angle-sphere">
        <ellipse cx="0" cy="0" rx="46" ry="46" className="new-angle-ring" />
        <circle cx="0" cy="0" r="9" className="new-angle-subject" />
        <path d="M -5 6 L 0 13 L 5 6" className="new-angle-facing" />
      </svg>
      <div ref={stops} role="radiogroup" aria-label="Where the camera stands around the subject" className="new-angle-stops">
        {azimuths.map((name, index) => {
          const rotate = index * 45, point = ringPoint(rotate, 38), checked = view.rotate === rotate
          return <button key={name} type="button" role="radio" aria-checked={checked} aria-label={`${name[0].toUpperCase()}${name.slice(1)}`} title={name}
            tabIndex={checked ? 0 : -1} className={checked ? 'active' : undefined}
            style={{ left: `${50 + point.x / 1.2}%`, top: `${50 + point.y / 1.2}%` }}
            onClick={() => choose({ ...view, rotate })}
            onKeyDown={event => {
              if (event.key === 'ArrowRight' || event.key === 'ArrowDown') { event.preventDefault(); step(1) }
              if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') { event.preventDefault(); step(-1) }
            }}>
            {checked && <Camera size={13} />}
          </button>
        })}
      </div>
    </div>
    <div className="new-angle-turns">
      <button type="button" className="secondary compact" onClick={() => choose(turn(view, -1))}><RotateCcw size={14} />Turn left 45°</button>
      <button type="button" className="secondary compact" onClick={() => choose(turn(view, 1))}><RotateCw size={14} />Turn right 45°</button>
    </div>
    <fieldset className="new-angle-choice"><legend>Tilt</legend>
      {tilts.map(item => <label key={item.value}><input type="radio" name={`new-angle-tilt-${asset.id}`} checked={view.tilt === item.value} onChange={() => choose({ ...view, tilt: item.value })} />{item.label}</label>)}
    </fieldset>
    <fieldset className="new-angle-choice"><legend>Zoom</legend>
      {zooms.map(item => <label key={item.value}><input type="radio" name={`new-angle-zoom-${asset.id}`} checked={view.zoom === item.value} onChange={() => choose({ ...view, zoom: item.value })} />{item.label}</label>)}
    </fieldset>
    <p className="model-note" data-testid="new-angle-view"><strong>{describeView(view)}</strong></p>
    <label className="new-angle-shot">Shot for the draft
      <select aria-label="Shot for the new angle draft" value={shotId} onChange={event => { setShotId(event.target.value); setError(undefined); setStale(false); setQueued(undefined) }}>
        <option value="">Choose a shot</option>
        {shots.map(item => <option key={item.id} value={item.id}>{item.code}{item.title ? ` · ${item.title}` : ''}{item.id === origin?.id ? ' · this picture\'s shot' : ''}</option>)}
      </select>
    </label>
    {engineError
      ? <div role="alert"><p className="form-error">{engineError}</p>
          <button type="button" className="secondary compact" onClick={() => setAttempt(value => value + 1)}><RefreshCw size={14} />Check again</button></div>
      : engine === undefined
      ? <p className="model-note"><LoaderCircle className="spin" size={14} /> Asking whether ComfyUI can make a new angle…</p>
      : !ready
      ? <><p className="model-note" data-testid="new-angle-readiness" data-state={engine?.state ?? 'Missing'}>{engine?.detail ?? 'This Framewright has no new-angle engine.'}</p>
          <button type="button" className="secondary compact" onClick={() => setAttempt(value => value + 1)}><RefreshCw size={14} />Check again</button></>
      : queued
      ? <p className="model-note" role="status" data-testid="new-angle-queued"><LoaderCircle className="spin" size={14} /> {queued} It keeps going if you leave this screen.</p>
      : <button type="button" className="primary compact" data-testid="new-angle-action" disabled={busy || !shot} onClick={() => void generate()}>
          {busy ? <LoaderCircle className="spin" size={15} /> : <Camera size={15} />}{shot ? `Generate new angle on ${shot.code}` : 'Choose a shot to generate'}
        </button>}
    {done && <p className="model-note" role="status" data-testid="new-angle-done"><CheckCircle2 size={14} /> {done}</p>}
    {error && <div role="alert"><p className="form-error">{error}</p>
      {stale && <button type="button" className="secondary compact" onClick={() => void reload()}><RefreshCw size={14} />Reload the shots</button>}</div>}
    <p className="model-note new-angle-note">The draft is a new picture for review; this one stays as it is.</p>
  </section>
}
