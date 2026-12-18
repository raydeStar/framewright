import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { studioApi } from '../api'
import type {
  MotionCandidateSummary, MotionContactMeasureSummary, MotionLibraryOverview, MotionPlanSpanRequest, MotionPlanVerdict,
  MotionSequenceSummary, SceneInstanceSummary, ScenePerformanceSummary, SceneSummary,
} from '../types'

const footWords: Record<string, string> = { Left: 'left foot', Right: 'right foot', Both: 'both feet' }
const stateWords: Record<string, string> = {
  Queued: 'Waiting for the compiler', Running: 'The compiler is working', Completed: 'Candidate ready',
  Refused: 'The compiler refused', Failed: 'Failed', Interrupted: 'Interrupted',
}
const busyStates = new Set(['Queued', 'Running'])
const mm = (value: number) => `${value.toFixed(3)} mm`
const cm = (value: number, digits = 2) => `${value.toFixed(digits)} cm`
const sentence = (text: string) => /[.!?]$/.test(text.trim()) ? text.trim() : `${text.trim()}.`
const samePlan = (a: MotionPlanSpanRequest[], b: MotionPlanSpanRequest[]) =>
  a.length === b.length && a.every((span, index) => span.actionId === b[index].actionId
    && span.startFrame === b[index].startFrame && span.endFrame === b[index].endFrame)

/**
 * P04 · a motion candidate for the selected actor's held contact. The artist
 * plans one to four library actions, checks the transitions, and asks the
 * compiler for a candidate that holds the contact. When the compiler offers
 * animation-sequence, the whole plan is assembled into one clip from frame 0
 * and each hand-over is measured; otherwise only the span that holds the
 * contact is compiled, and the panel says so. The compiler's baseline and
 * candidate are compared here; approving keeps the clip and changes nothing
 * else. Using an approved clip in the performance is its own step.
 *
 * It opens on demand. Describing the compiler starts a compiler process (about
 * six seconds for the real one), so it happens once per opening, never on
 * every actor selection or scene save.
 */
export default function MotionCandidatePanel({ sceneId, sceneVersion, sceneDirty, actor, instances, onToast, onUsed }: {
  sceneId: string
  sceneVersion: number
  sceneDirty: boolean
  actor: SceneInstanceSummary
  instances: SceneInstanceSummary[]
  onToast: (message: string) => void
  /** The scene the server saved when an approved clip was put into the performance. */
  onUsed: (scene: SceneSummary) => void
}) {
  const [overview, setOverview] = useState<MotionLibraryOverview>()
  const [performance, setPerformance] = useState<ScenePerformanceSummary>()
  const [attempts, setAttempts] = useState<MotionCandidateSummary[]>([])
  const [libraryId, setLibraryId] = useState('')
  const [contactId, setContactId] = useState('')
  const [spans, setSpans] = useState<MotionPlanSpanRequest[]>([])
  const [verdict, setVerdict] = useState<{ plan: MotionPlanSpanRequest[]; result: MotionPlanVerdict }>()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  const [loadError, setLoadError] = useState<string>()
  const makeKey = useRef<{ plan: string; key: string }>(undefined)
  const [open, setOpen] = useState(false)
  const described = useRef<MotionLibraryOverview>(undefined)

  const refreshAttempts = useCallback(async () => {
    setAttempts(await studioApi.motionCandidates(sceneId, actor.id))
  }, [sceneId, actor.id])

  const load = useCallback(async () => {
    setLoadError(undefined)
    try {
      const [library, read, list] = await Promise.all([
        described.current ?? studioApi.motionLibrary(), studioApi.scenePerformance(sceneId, actor.id), studioApi.motionCandidates(sceneId, actor.id),
      ])
      described.current = library
      setOverview(library); setPerformance(read); setAttempts(list)
      const firstLibrary = library.libraries.find(item => item.available) ?? library.libraries[0]
      setLibraryId(current => library.libraries.some(item => item.id === current) ? current : firstLibrary?.id ?? '')
      const contacts = read.source === 'Performance' ? read.payload.contacts : []
      setContactId(current => contacts.some(item => item.id === current) ? current : contacts[0]?.id ?? '')
      setSpans(current => {
        if (current.length > 0 || contacts.length === 0) return current
        // A first plan: one action that aims at an anchor, around the held window.
        // An assembled clip plays from frame 0, so an idle fills the wait before it.
        const reach = library.actions.find(action => action.targetKind === 'Anchor' && action.available)
        const idle = library.actions.find(action => action.id === 'idle' && action.available)
        const contact = contacts[0]
        if (!reach) return current
        const reachStart = Math.max(0, contact.startFrame - 12)
        const reachSpan = { actionId: reach.id, startFrame: reachStart, endFrame: Math.min(read.payload.durationFrames, contact.endFrame + 12) }
        const overlap = Math.min(3, library.maxOverlapFrames)
        return library.compiler.assembles && idle && reachStart > 0 && overlap > 0
          ? [{ actionId: idle.id, startFrame: 0, endFrame: reachStart + overlap }, reachSpan]
          : [reachSpan]
      })
    } catch (reason) {
      setLoadError(reason instanceof Error ? reason.message : 'Motion candidates could not be read.')
    }
  }, [sceneId, actor.id])

  useEffect(() => { if (open) void load() }, [load, open, sceneVersion])

  // While the compiler works, its progress is read rather than guessed.
  const working = attempts.some(attempt => busyStates.has(attempt.state))
  useEffect(() => {
    if (!working || !open) return
    const timer = window.setInterval(() => { void refreshAttempts().catch(() => undefined) }, 750)
    return () => window.clearInterval(timer)
  }, [working, open, refreshAttempts])

  const library = overview?.libraries.find(item => item.id === libraryId)
  const contacts = performance?.source === 'Performance' ? performance.payload.contacts : []
  const contact = contacts.find(item => item.id === contactId)
  const checked = verdict && samePlan(verdict.plan, spans) ? verdict.result : undefined
  const planKey = JSON.stringify({ libraryId, contactId, spans })

  const editSpan = (index: number, change: Partial<MotionPlanSpanRequest>) => {
    setSpans(current => current.map((span, at) => at === index ? { ...span, ...change } : span))
  }
  const addSpan = () => setSpans(current => {
    const last = current[current.length - 1]
    const start = last ? Math.max(0, last.endFrame - 6) : 0
    const action = overview?.actions.find(item => item.available)?.id ?? overview?.actions[0]?.id ?? 'idle'
    return [...current, { actionId: action, startFrame: start, endFrame: Math.min(performance?.payload.durationFrames ?? start + 24, start + 24) }]
  })

  const check = async () => {
    setBusy(true); setError(undefined)
    const plan = spans.map(span => ({ ...span }))
    try {
      setVerdict({ plan, result: await studioApi.checkMotionPlan(sceneId, actor.id, { libraryId, contactId, spans: plan, assemble: overview?.compiler.assembles ?? false }) })
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'That plan could not be checked.')
    } finally { setBusy(false) }
  }

  const create = async (body: { spans: MotionPlanSpanRequest[]; contactId: string; libraryId: string; correctionOf?: string; adjustCm?: number[]; driftToleranceMm?: number }, key: string) => {
    if (!performance) return
    setBusy(true); setError(undefined)
    try {
      const attempt = await studioApi.createMotionCandidate(sceneId, actor.id, {
        ...body, expectedSceneVersion: sceneVersion, expectedPerformanceRevision: performance.revision, idempotencyKey: key,
      })
      onToast(`Motion candidate ${attempt.number} sent to the compiler.`)
      makeKey.current = undefined
      await refreshAttempts()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The candidate could not be started.')
    } finally { setBusy(false) }
  }

  const make = () => {
    // A retry of the same plan reuses its key, so a lost answer cannot start a second attempt.
    if (makeKey.current?.plan !== planKey) makeKey.current = { plan: planKey, key: crypto.randomUUID() }
    void create({ spans, contactId, libraryId }, makeKey.current.key)
  }

  const decide = async (attempt: MotionCandidateSummary, decision: 'Approved' | 'Rejected', note: string) => {
    setBusy(true); setError(undefined)
    try {
      await studioApi.decideMotionCandidate(attempt.id, { decision, note })
      onToast(`Motion candidate ${attempt.number} ${decision === 'Approved' ? 'approved' : 'rejected'}.`)
      await refreshAttempts()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'That decision could not be saved.')
    } finally { setBusy(false) }
  }

  const useKeys = useRef(new Map<string, string>())
  const use = async (attempt: MotionCandidateSummary) => {
    if (!performance) return
    setBusy(true); setError(undefined)
    let key = useKeys.current.get(attempt.id)
    if (!key) { key = crypto.randomUUID(); useKeys.current.set(attempt.id, key) }
    try {
      const used = await studioApi.useMotionCandidate(attempt.id, {
        expectedSceneVersion: sceneVersion, expectedPerformanceRevision: performance.revision, idempotencyKey: key,
      })
      onToast(`${actor.name} now plays motion candidate ${attempt.number}: performance revision ${used.performance.revision}.`)
      onUsed(used.scene)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'That candidate could not be used.')
    } finally { setBusy(false) }
  }

  const corrected = useMemo(() => new Set(attempts.map(attempt => attempt.correctionOf).filter(Boolean)), [attempts])

  const shell = (body: ReactNode) => <section data-testid="motion-candidates" aria-label="Motion candidates" className="motion-candidates">
    <details open={open} onToggle={event => {
      const opening = event.currentTarget.open
      // Closing forgets the description, so the next opening asks the compiler again.
      if (!opening) described.current = undefined
      setOpen(opening)
    }}>
      <summary data-testid="motion-candidates-summary"><h2>Motion candidate</h2></summary>
      {open && body}
    </details>
  </section>
  if (!open) return shell(null)
  if (loadError) return shell(<p className="model-note" role="status">{loadError}</p>)
  if (!overview || !performance) return shell(<p className="model-note" role="status">Reading the motion library…</p>)

  const compilerNote = !overview.compiler.available ? overview.compiler.unavailable : null
  const canMake = !busy && !sceneDirty && !!checked?.ok && overview.compiler.available && !!library?.available && !!contact
  return shell(<>
    <p className="model-note" data-testid="motion-compiler-status" role="status" data-assembles={overview.compiler.assembles}>{compilerNote
      ?? `The compiler can make a candidate that holds a contact${overview.compiler.version ? ` (${overview.compiler.version})` : ''}${overview.compiler.assembles
        ? ', assembling the whole plan into one clip' : ''}. It runs on this workstation; nothing leaves it.`}</p>

    <details className="motion-actions" data-testid="motion-action-library" open>
      <summary>Actions in {library?.name ?? 'the library'}</summary>
      <ul data-testid="motion-actions">
        {overview.actions.map(action => {
          const source = action.sources.find(item => item.libraryId === libraryId)
          return <li key={action.id} data-testid={`motion-action-${action.id}`} data-available={action.available && !!source?.available}>
            <strong>{action.label}</strong>
            {source?.available
              ? <span> · {source.clip} {source.sourceIn}–{source.sourceOut} s · {footWords[source.entryFoot] ?? source.entryFoot} to {footWords[source.exitFoot] ?? source.exitFoot}
                {source.declaredSpeedCmPerSecond > 0 ? ` · ${source.declaredSpeedCmPerSecond} cm/s` : ''} <em>(declared)</em></span>
              : <span className="motion-unavailable"> · Unavailable: {source?.unavailable ?? action.unavailable}</span>}
          </li>
        })}
      </ul>
      <p className="model-note">Feet, speeds and events are what the library declares. They are not measured.</p>
    </details>

    {overview.libraries.length > 1 && <label>Library<select aria-label="Motion library" data-testid="motion-library" value={libraryId}
      onChange={event => setLibraryId(event.target.value)}>
      {overview.libraries.map(item => <option key={item.id} value={item.id}>{item.name}{item.available ? '' : ' (unavailable)'}</option>)}
    </select></label>}
    {library && !library.available && <ul className="performance-problems" role="status">{library.problems.map(problem => <li key={problem}>{problem}</li>)}</ul>}

    {contacts.length === 0
      ? <p className="model-note" data-testid="motion-needs-contact" role="status">Save a performance with a held contact first. A candidate is made to hold one.</p>
      : <>
        <label>Hold<select aria-label="Contact to hold" data-testid="motion-contact" value={contactId} onChange={event => setContactId(event.target.value)}>
          {contacts.map(item => {
            const prop = instances.find(instance => instance.id === item.propInstanceId)
            return <option key={item.id} value={item.id}>{item.effector} on {prop?.name ?? 'a missing object'} · frames {item.startFrame}–{item.endFrame}</option>
          })}
        </select></label>

        <fieldset className="motion-plan" data-testid="motion-plan">
          <legend>Plan · up to {overview.maxSpans} actions</legend>
          {spans.map((span, index) => <div key={index} className="motion-span" data-testid={`motion-span-${index}`}>
            <label>Action<select aria-label={`Action ${index + 1}`} data-testid={`motion-span-action-${index}`} value={span.actionId}
              onChange={event => editSpan(index, { actionId: event.target.value })}>
              {overview.actions.map(action => <option key={action.id} value={action.id}>{action.label}</option>)}
            </select></label>
            <label>From<input type="number" min={0} step={1} aria-label={`Action ${index + 1} from frame`} data-testid={`motion-span-start-${index}`}
              value={span.startFrame} onChange={event => editSpan(index, { startFrame: Math.round(Number(event.target.value)) })} /></label>
            <label>To<input type="number" min={0} step={1} aria-label={`Action ${index + 1} to frame`} data-testid={`motion-span-end-${index}`}
              value={span.endFrame} onChange={event => editSpan(index, { endFrame: Math.round(Number(event.target.value)) })} /></label>
            <button type="button" className="icon-button" aria-label={`Remove action ${index + 1}`} disabled={spans.length === 1}
              onClick={() => setSpans(current => current.filter((_, at) => at !== index))}>×</button>
          </div>)}
          <div className="scene-placement-actions">
            <button type="button" data-testid="motion-add-span" disabled={spans.length >= overview.maxSpans} onClick={addSpan}>Add an action</button>
          </div>
          <p className="model-note">Actions that follow each other overlap by a few frames (at most {overview.maxOverlapFrames}) on the same foot. A held hand is never blended across a hand-over.
            {overview.compiler.assembles ? ' The first action starts at frame 0.' : ''}</p>
        </fieldset>

        <div className="scene-placement-actions">
          <button type="button" data-testid="motion-check" disabled={busy || spans.length === 0 || !contactId} onClick={() => void check()}>Check the plan</button>
          <button type="button" className="primary" data-testid="motion-make" disabled={!canMake} onClick={make}>Make candidate</button>
        </div>
        {sceneDirty && <p className="model-note" role="status">Save the scene and the performance first: a candidate is made from them as they are saved.</p>}

        {checked && <div className="motion-verdict" data-testid="motion-verdict" data-ok={checked.ok} role="status">
          <p><strong>{checked.ok ? 'This plan can be compiled.' : 'This plan cannot be compiled yet.'}</strong></p>
          {checked.transitions.length > 0 && <ul className="motion-transitions">
            {checked.transitions.map(transition => <li key={`${transition.from}-${transition.to}`} data-testid={`motion-transition-${transition.from}`} data-ok={transition.ok}>
              <span>{transition.ok ? '✓' : '✗'}</span> {transition.verdict}</li>)}
          </ul>}
          {checked.problems.length > 0 && <ul className="performance-problems" data-testid="motion-plan-problems">
            {checked.problems.map(problem => <li key={problem}>{problem}</li>)}</ul>}
          {checked.notes.length > 0 && <ul className="motion-notes">{checked.notes.map(note => <li key={note}>{note}</li>)}</ul>}
        </div>}
      </>}
    <p className="model-note" data-testid="motion-assembly-note">{overview.assemblyNote}</p>
    {error && <p className="form-error" role="alert" data-testid="motion-error">{error}</p>}

    {attempts.length > 0 && <ol className="motion-attempts" data-testid="motion-attempts" reversed>
      {attempts.map(attempt => <MotionAttempt key={attempt.id} attempt={attempt} busy={busy} sceneDirty={sceneDirty}
        corrected={corrected.has(attempt.id)} onDecide={decide} onUse={use}
        onCorrect={(adjustCm, driftToleranceMm) => void create({
          spans: attempt.plan.map(span => ({ actionId: span.actionId, startFrame: span.startFrame, endFrame: span.endFrame })),
          contactId: attempt.contactId, libraryId: attempt.libraryId, correctionOf: attempt.id, adjustCm, driftToleranceMm,
        }, crypto.randomUUID())} />)}
    </ol>}
  </>)
}

function Measure({ label, testId, measure }: { label: string; testId: string; measure: MotionContactMeasureSummary }) {
  return <tr data-testid={testId} data-passed={measure.passed} data-drift={measure.tangentialDriftMm}>
    <th scope="row">{label}</th>
    <td>{mm(measure.tangentialDriftMm)}</td>
    <td>{mm(measure.penetrationMm)}</td>
    <td>{measure.passed ? 'Holds' : 'Slips'}</td>
  </tr>
}

/**
 * The compiler's measurements of each hand-over in an assembled clip, under the
 * contact numbers. One small two-column table per hand-over, so it fits the
 * inspector's width on a desktop and a tablet.
 */
function HandOvers({ number, sequence }: { number: number; sequence: MotionSequenceSummary }) {
  return <div className="motion-sequence" data-testid="motion-sequence" data-total-frames={sequence.totalFrames}>
    <p className="model-note">{sequence.clip} · frames 0–{sequence.totalFrames - 1} · {sequence.root === 'root_driven' ? 'travel carried on' : 'in place'}.
      {sequence.transitions.length === 0 ? ' One action: nothing is blended.' : ' Each hand-over as the compiler measured it, not reviewed:'}</p>
    {sequence.transitions.map(transition => {
      const planted = transition.feet.filter(foot => foot.planted && foot.slideCm !== null)
      const slide = planted.length > 0 ? Math.max(...planted.map(foot => foot.slideCm ?? 0)) : null
      return <table key={transition.from} className="motion-handover" data-testid={`motion-handover-${transition.from}`} data-passed={transition.passed}
        data-velocity={transition.velocityJumpCmPerSecond} data-slide={slide ?? ''} aria-label={`Attempt ${number}: hand-over ${transition.label}`}>
        <caption>{transition.label} · frames {transition.startFrame}–{transition.endFrame}</caption>
        <tbody>
          <tr><th scope="row">Pose gap</th><td>{cm(transition.poseGapStartCm)} → {cm(transition.poseGapEndCm)}</td></tr>
          <tr><th scope="row">Velocity jump</th><td>{transition.velocityJumpCmPerSecond.toFixed(1)} cm/s · {transition.velocityJumpJoint}, frame {transition.velocityJumpFrame}
            {' '}· the clips reach {transition.sourcesVelocityJumpCmPerSecond.toFixed(1)}, limit {transition.allowedVelocityJumpCmPerSecond.toFixed(0)}</td></tr>
          <tr><th scope="row">Feet</th><td>{slide === null ? 'no foot planted in both' : `${planted.length} planted, slide ≤ ${cm(slide, 4)}`}</td></tr>
          <tr><th scope="row">Root</th><td>{cm(transition.rootGapCm, 3)}, {transition.headingGapDegrees.toFixed(2)}°</td></tr>
          <tr><th scope="row">Verdict</th><td>{transition.passed ? 'Within tolerance' : 'Beyond tolerance'}</td></tr>
        </tbody>
      </table>
    })}
  </div>
}

function MotionAttempt({ attempt, busy, sceneDirty, corrected, onDecide, onUse, onCorrect }: {
  attempt: MotionCandidateSummary
  busy: boolean
  sceneDirty: boolean
  corrected: boolean
  onDecide: (attempt: MotionCandidateSummary, decision: 'Approved' | 'Rejected', note: string) => Promise<void>
  onUse: (attempt: MotionCandidateSummary) => Promise<void>
  onCorrect: (adjustCm?: number[], driftToleranceMm?: number) => void
}) {
  const [note, setNote] = useState('')
  const [adjust, setAdjust] = useState<number[]>(attempt.inputs.adjustCm)
  const [tolerance, setTolerance] = useState(attempt.inputs.driftToleranceMm)
  const decided = attempt.decision !== 'Pending'
  const canCorrect = !corrected && (attempt.state === 'Refused' || attempt.decision === 'Rejected')
  const adjustChanged = adjust.some((value, index) => value !== attempt.inputs.adjustCm[index])
  const toleranceChanged = tolerance !== attempt.inputs.driftToleranceMm
  return <li className="motion-attempt" data-testid={`motion-attempt-${attempt.number}`} data-state={attempt.state}
    data-decision={attempt.decision} data-stale={attempt.stale} data-clip-asset={attempt.clipAssetId ?? ''} data-clip-hash={attempt.clipContentHash ?? ''}>
    <p><strong>Attempt {attempt.number}</strong>{attempt.correctionOf ? ' · a correction' : ''} · <span data-testid="motion-attempt-state">{stateWords[attempt.state] ?? attempt.state}</span></p>
    <p className="model-note" role="status">{attempt.progress}</p>
    {attempt.refusal && <p className="form-error" data-testid="motion-attempt-refusal">{attempt.refusal}</p>}
    {attempt.failure && <p className="form-error" data-testid="motion-attempt-failure">{attempt.failure}</p>}
    {attempt.stale && <p className="model-note" data-testid="motion-attempt-stale" role="status">Stale: {attempt.staleReason} It is kept, but it is not used.</p>}
    <p className="model-note" data-testid="motion-attempt-inputs" data-assembled={attempt.assembled}>Anchor {attempt.inputs.anchorId} at {attempt.inputs.anchorCm.join(', ')} cm (actor space, Z up)
      {attempt.inputs.adjustCm.some(value => value !== 0) ? `, moved ${attempt.inputs.adjustCm.join(', ')} cm` : ''} · {attempt.inputs.clip} from frame {attempt.inputs.clipStartFrame}
      {attempt.assembled ? ' · the whole plan in one clip' : ' · the span that holds the contact'}.</p>

    {attempt.baseline && attempt.candidate && <table className="performance-sheet motion-compare" data-testid="motion-compare" aria-label={`Attempt ${attempt.number}: baseline against candidate`}>
      <thead><tr><th scope="col">Contact</th><th scope="col">Drift</th><th scope="col">Penetration</th><th scope="col">Verdict</th></tr></thead>
      <tbody>
        <Measure label="Library clip" testId="motion-baseline" measure={attempt.baseline} />
        <Measure label="Candidate" testId="motion-candidate" measure={attempt.candidate} />
      </tbody>
    </table>}
    {attempt.sequence && <HandOvers number={attempt.number} sequence={attempt.sequence} />}
    {attempt.state === 'Completed' && <ul className="motion-checks" data-testid="motion-checks">
      <li>Tolerance {attempt.inputs.driftToleranceMm} mm drift, {attempt.inputs.penetrationToleranceMm} mm penetration.</li>
      <li>{attempt.onlyChainChanged ? `Only the ${attempt.inputs.effectorName.replace('_', ' ')} chain changed.` : 'Other bones changed.'}</li>
      <li>{attempt.modelPreserved ? 'The model is unchanged.' : 'The model changed.'} {attempt.skeletonBones} bones.</li>
      {attempt.events.map(event => <li key={event.id}>{event.name}: frame {event.frame}{event.covered ? ` → frame ${event.outputFrame}` : ` · ${event.note ?? 'not compiled'}`}</li>)}
      {attempt.adopted && <li>Finished while Framewright was closed, and adopted after its receipt was checked.</li>}
      <li>Clip {attempt.clipName} · <code data-testid="motion-clip-hash">{attempt.clipContentHash?.slice(0, 12)}</code></li>
    </ul>}

    {attempt.state === 'Completed' && !decided && <div className="motion-decide">
      <label>Note<textarea aria-label={`Attempt ${attempt.number} note`} data-testid="motion-note" value={note} rows={2}
        onChange={event => setNote(event.target.value)} /></label>
      <div className="scene-placement-actions">
        <button type="button" className="primary" data-testid="motion-approve" disabled={busy} onClick={() => void onDecide(attempt, 'Approved', note)}>Approve</button>
        <button type="button" data-testid="motion-reject" disabled={busy || note.trim().length === 0} onClick={() => void onDecide(attempt, 'Rejected', note)}>Reject</button>
      </div>
      <p className="model-note">Approving keeps this clip. It does not change the performance until you use it.</p>
    </div>}
    {decided && <p data-testid="motion-decision" className="model-note">{attempt.decision}. {attempt.decisionNote ? `Note: ${sentence(attempt.decisionNote)} ` : ''}The decision is final.</p>}

    {canCorrect && <fieldset className="motion-correct" data-testid="motion-correct-fields">
      <legend>Correct one thing and try again</legend>
      <div className="scene-vector"><span>Move the anchor (cm, actor space, Z up)</span><div>
        {['X', 'Y', 'Z'].map((axis, index) => <label key={axis}>{axis}<input type="number" step={0.5} min={-200} max={200} aria-label={`Move anchor ${axis} (cm)`}
          data-testid={`motion-adjust-${axis.toLowerCase()}`} value={adjust[index]} disabled={toleranceChanged}
          onChange={event => setAdjust(current => current.map((value, at) => at === index ? Number(event.target.value) : value))} /></label>)}
      </div></div>
      <label>Drift tolerance (mm)<input type="number" min={1} max={50} step={1} aria-label="Drift tolerance (mm)" data-testid="motion-tolerance"
        value={tolerance} disabled={adjustChanged} onChange={event => setTolerance(Number(event.target.value))} /></label>
      <button type="button" data-testid="motion-correct" disabled={busy || sceneDirty || (!adjustChanged && !toleranceChanged)}
        onClick={() => onCorrect(adjustChanged ? adjust : undefined, toleranceChanged ? tolerance : undefined)}>Make attempt {attempt.number + 1}</button>
    </fieldset>}

    {attempt.decision === 'Approved' && (attempt.usedInRevision
      ? <p className="model-note" data-testid="motion-used">In performance revision {attempt.usedInRevision}.</p>
      : <div className="scene-placement-actions">
        <button type="button" data-testid="motion-use" disabled={busy || sceneDirty || attempt.stale} onClick={() => void onUse(attempt)}>Use in performance</button>
        <p className="model-note" data-testid="motion-use-note">{attempt.assembled
          ? 'This saves a new performance revision whose clip is this one, played from frame 0, where the compiler placed it: every beat plays on its own frame.'
          : `This saves a new performance revision whose clip is this one, played from frame 0. The compiler placed the hold from frame ${attempt.inputs.clipStartFrame}; this build does not offset a clip, so check the timing.`}</p>
      </div>)}
  </li>
}
