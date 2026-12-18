import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import { studioApi } from '../api'
import type { MotionCandidateSummary, MotionPackageExportsSummary, MotionPackageSummary, SceneInstanceSummary } from '../types'

const stateWords: Record<string, string> = {
  Queued: 'Waiting for the compiler', Running: 'The compiler is packaging', Completed: 'Packaged and verified',
  Refused: 'The compiler refused', Failed: 'Failed', Interrupted: 'Interrupted',
}
const kindWords: Record<string, string> = {
  gameplay: 'Gameplay', audio: 'Audio', fx: 'Effects', contact_open: 'Contact opens', contact_close: 'Contact closes',
}
const busyStates = new Set(['Queued', 'Running'])
const size = (bytes: number) => bytes >= 1048576 ? `${(bytes / 1048576).toFixed(2)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`
const time = (numerator: number, denominator: number) => denominator === 1 ? `${numerator} s` : `${numerator}/${denominator} s`

/**
 * G02 · an approved motion candidate as a game-engine motion package. The
 * artist names the clip and says what each event is for; the compiler builds
 * the folder (rig, clip FBX and GLB, exact events, the contact and its weight
 * curve), and Framewright verifies it file by file before offering it as a zip.
 * The same choices give the same package; a changed choice makes the next
 * revision. Nothing here changes the performance or the approved candidate.
 *
 * It opens on demand: describing the compiler starts a process, so it is
 * asked once per opening and per chosen attempt, never on every selection.
 */
export default function MotionPackageExportPanel({ sceneId, actor, onToast }: {
  sceneId: string
  actor: SceneInstanceSummary
  onToast: (message: string) => void
}) {
  const [open, setOpen] = useState(false)
  const [approved, setApproved] = useState<MotionCandidateSummary[]>()
  const [attemptId, setAttemptId] = useState('')
  const [view, setView] = useState<MotionPackageExportsSummary>()
  const [clipName, setClipName] = useState('')
  const [kinds, setKinds] = useState<Record<string, string>>({})
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  const [loadError, setLoadError] = useState<string>()
  const exportKey = useRef<{ choice: string; key: string }>(undefined)

  const loadAttempts = useCallback(async () => {
    setLoadError(undefined)
    try {
      const list = (await studioApi.motionCandidates(sceneId, actor.id)).filter(attempt => attempt.decision === 'Approved')
      setApproved(list)
      setAttemptId(current => list.some(attempt => attempt.id === current) ? current : list[0]?.id ?? '')
    } catch (reason) {
      setLoadError(reason instanceof Error ? reason.message : 'Approved motion candidates could not be read.')
    }
  }, [sceneId, actor.id])

  const loadView = useCallback(async (id: string) => {
    setView(undefined); setError(undefined)
    try {
      const read = await studioApi.motionPackages(id)
      setView(read)
      setClipName(read.defaultClipName)
      setKinds(Object.fromEntries(read.events.map(event => [event.name, event.kind])))
    } catch (reason) {
      setLoadError(reason instanceof Error ? reason.message : 'This attempt\'s packages could not be read.')
    }
  }, [])

  useEffect(() => { if (open) void loadAttempts() }, [open, loadAttempts])
  useEffect(() => { if (open && attemptId) void loadView(attemptId) }, [open, attemptId, loadView])

  // While the compiler works, each unfinished package is read rather than guessed.
  const working = view?.packages.filter(item => busyStates.has(item.state)) ?? []
  const workingIds = working.map(item => item.id).join(',')
  useEffect(() => {
    if (!open || workingIds.length === 0) return
    const timer = window.setInterval(() => {
      void Promise.all(workingIds.split(',').map(id => studioApi.motionPackage(id))).then(fresh => setView(current => current && {
        ...current, packages: current.packages.map(item => fresh.find(update => update.id === item.id) ?? item),
      })).catch(() => undefined)
    }, 750)
    return () => window.clearInterval(timer)
  }, [open, workingIds])

  const exportPackage = async () => {
    if (!view) return
    const eventKinds = Object.fromEntries(view.events.filter(event => !event.kindFixed).map(event => [event.name, kinds[event.name] ?? event.kind]))
    // A retry of the same choices reuses its key, so a lost answer cannot start a second export.
    const choice = JSON.stringify({ attemptId: view.attemptId, clipName, eventKinds })
    if (exportKey.current?.choice !== choice) exportKey.current = { choice, key: crypto.randomUUID() }
    setBusy(true); setError(undefined)
    try {
      const made = await studioApi.exportMotionPackage(view.attemptId, { clipName, eventKinds, idempotencyKey: exportKey.current.key })
      onToast(made.reused
        ? `${made.clipName} revision ${made.revision} already holds these choices; nothing new was made.`
        : `Packaging ${made.clipName} revision ${made.revision} for a game engine.`)
      setView(current => current && {
        ...current, packages: [made, ...current.packages.filter(item => item.id !== made.id)].sort((a, b) => b.revision - a.revision),
      })
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The package could not be started.')
    } finally { setBusy(false) }
  }

  const shell = (body: ReactNode) => <section data-testid="motion-packages" aria-label="Game-engine motion package" className="motion-candidates motion-packages">
    <details open={open} onToggle={event => setOpen(event.currentTarget.open)}>
      <summary data-testid="motion-packages-summary"><h2>Game-engine package</h2></summary>
      {open && body}
    </details>
  </section>
  if (!open) return shell(null)
  if (loadError) return shell(<p className="form-error" role="alert" data-testid="motion-packages-error">{loadError}</p>)
  if (!approved) return shell(<p className="model-note" role="status">Reading approved candidates…</p>)
  if (approved.length === 0) return shell(<>
    <p className="model-note" data-testid="motion-packages-none" role="status">Approve a motion candidate first: only an approved clip goes into a game-engine package.</p>
    <button type="button" className="secondary" data-testid="motion-packages-refresh" onClick={() => void loadAttempts()}>Check again</button>
  </>)

  const busyNow = busy || working.length > 0
  const nameOk = /^[A-Za-z][A-Za-z0-9_]{0,63}$/.test(clipName)
  return shell(<>
    <div className="motion-package-choose">
      <label>Approved candidate<select aria-label="Approved candidate to package" data-testid="motion-package-attempt" value={attemptId}
        onChange={event => setAttemptId(event.target.value)}>
        {approved.map(attempt => <option key={attempt.id} value={attempt.id}>Attempt {attempt.number} · {attempt.clipName} · {attempt.clipContentHash?.slice(0, 12)}</option>)}
      </select></label>
      <button type="button" className="secondary" data-testid="motion-packages-refresh" onClick={() => void loadAttempts()}>Check again</button>
    </div>
    {!view ? <p className="model-note" role="status">Asking the compiler what it can package…</p> : <>
      <p className="model-note" data-testid="motion-package-status" role="status" data-exportable={view.exportable}>{view.exportable
        ? `The compiler builds a framewright.motion-package/1 folder${view.compilerVersion ? ` (${view.compilerVersion})` : ''}: the rig, the clip as FBX and GLB, exact events and the ${view.weightCurve} curve. It runs on this workstation; nothing leaves it.`
        : view.unavailable}</p>
      {view.events.length > 0 && <fieldset className="motion-plan motion-package-form" data-testid="motion-package-form">
        <legend>Package attempt {view.attemptNumber} · {view.skeletonProfile} · {view.licenseId}</legend>
        <label>Clip name in the engine<input aria-label="Clip name in the engine" data-testid="motion-package-clip-name" value={clipName}
          maxLength={64} onChange={event => setClipName(event.target.value)} /></label>
        {!nameOk && <p className="form-error" role="alert">Start with a letter; use letters, digits and underscores only.</p>}
        <table className="performance-sheet motion-package-events" aria-label="Events in the package">
          <thead><tr><th scope="col">Event</th><th scope="col">Time in the clip</th><th scope="col">Kind</th></tr></thead>
          <tbody>{view.events.map(event => <tr key={event.name} data-testid={`motion-package-event-${event.name}`}>
            <th scope="row">{event.name}</th>
            <td>{time(event.numerator, event.denominator)} <small>({event.seconds.toFixed(4)} s)</small></td>
            <td>{event.kindFixed
              ? <span data-testid={`motion-package-kind-${event.name}`} data-kind={event.kind}>{kindWords[event.kind]}</span>
              : <select aria-label={`Kind of ${event.name}`} data-testid={`motion-package-kind-${event.name}`} data-kind={kinds[event.name] ?? event.kind}
                value={kinds[event.name] ?? event.kind} onChange={changed => setKinds(current => ({ ...current, [event.name]: changed.target.value }))}>
                {view.choosableKinds.map(kind => <option key={kind} value={kind}>{kindWords[kind] ?? kind}</option>)}
              </select>}</td>
          </tr>)}</tbody>
        </table>
        <p className="model-note">The contact's edges are fixed. Times are exact fractions of a second, so an engine fires each event on the tick it belongs to.</p>
        <div className="scene-placement-actions">
          <button type="button" className="primary" data-testid="motion-package-export" disabled={busyNow || !view.exportable || !nameOk}
            onClick={() => void exportPackage()}>Export for a game engine</button>
        </div>
      </fieldset>}
      {error && <p className="form-error" role="alert" data-testid="motion-package-error">{error}</p>}
      {view.packages.length > 0 && <ol className="motion-attempts" data-testid="motion-package-list">
        {view.packages.map(item => <PackageRow key={item.id} item={item} />)}
      </ol>}
    </>}
  </>)
}

function PackageRow({ item }: { item: MotionPackageSummary }) {
  return <li className="motion-attempt motion-package" data-testid={`motion-package-${item.revision}`} data-state={item.state}
    data-manifest={item.manifestSha256 ?? ''} data-package-id={item.packageId}>
    <p><strong>{item.clipName} · revision {item.revision}</strong> · <span data-testid="motion-package-state">{stateWords[item.state] ?? item.state}</span></p>
    <p className="model-note" role="status">{item.progress}</p>
    {item.refusal && <p className="form-error" data-testid="motion-package-refusal">{item.refusal}</p>}
    {item.failure && <p className="form-error" data-testid="motion-package-failure">{item.failure}</p>}
    <ul className="motion-checks">
      <li>Package <code>{item.packageId}</code> · clip id <code>{item.clipId}</code> · attempt {item.attemptNumber}</li>
      <li>{item.events.map(event => `${event.name}: ${kindWords[event.kind] ?? event.kind} at ${time(event.numerator, event.denominator)}`).join(' · ')}</li>
      {item.state === 'Completed' && <>
        <li data-testid="motion-package-manifest">Manifest <code>{item.manifestSha256?.slice(0, 16)}</code> · {item.files.length} files · {size(item.bytes)}</li>
        {item.adopted && <li>Finished while Framewright was closed, and adopted after its receipt and files were checked.</li>}
      </>}
    </ul>
    {item.state === 'Completed' && <details className="motion-actions" data-testid="motion-package-files">
      <summary>Files</summary>
      <ul>{item.files.map(file => <li key={file.path}><code>{file.path}</code> · {size(file.bytes)} · <code>{file.sha256.slice(0, 12)}</code></li>)}</ul>
    </details>}
    {item.state === 'Completed' && <div className="scene-placement-actions">
      <a className="secondary button-link" data-testid={`motion-package-download-${item.revision}`} href={studioApi.motionPackageDownloadUrl(item.id)}
        download={`${item.packageId}.zip`}>Download package</a>
    </div>}
  </li>
}
