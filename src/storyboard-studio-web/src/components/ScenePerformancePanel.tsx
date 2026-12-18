import { useCallback, useEffect, useRef, useState, type CSSProperties } from 'react'
import { studioApi } from '../api'
import {
  addBeat, addContact, anchorIsStale, draftProblems, editBeat, editContact, EFFECTORS, effectorLabel, frameSeconds,
  isLocked, LOCKS, normalizePerformance, nudgeBeat, performanceStatus, pinPosition, pinRow, removeBeat, removeContact,
  samePerformance, startPerformance, withClipSpan,
} from '../performance'
import {
  changedRange, changesLocks, preservedLocksLine, proposalHeadline, proposalOriginLabel, proposalsInReviewOrder, proposalStateLabel, rangeProblem,
} from '../performanceProposals'
import { castAppearances, castCharacters, IDENTITY_MODES } from '../sceneCast'
import type {
  DirectorPerformanceView, PerformanceDiffItemV1, PerformanceEffector, PerformanceLocksV1, ReferenceSummary, SceneInstanceSummary,
  ScenePerformancePayloadV1, ScenePerformanceProposalSummary, ScenePerformanceSummary,
} from '../types'

const axes = ['X', 'Y', 'Z'] as const

/** An unsaved draft and the revision it was made on, kept by the scene while other objects are selected. */
export type PerformanceDraft = { performanceId: string | null; revision: number; draft: ScenePerformancePayloadV1 }

/** One beat, contact or span in a proposal, before and after. */
function DiffRows({ title, items }: { title: string; items: PerformanceDiffItemV1[] }) {
  if (items.length === 0) return null
  return <div className="performance-proposal-diff" role="group" aria-label={title}>
    <span>{title}</span>
    <ul>{items.map(item => <li key={item.id} data-change={item.change}>
      <strong>{item.label} · {item.change.toLowerCase()}</strong>
      <span><small>Before</small> {item.before ?? '—'}</span>
      <span><small>After</small> {item.after ?? '—'}</span>
    </li>)}</ul>
  </div>
}

/**
 * P02 · the selected actor's performance: one clip track with beat pins, a
 * timing sheet, a held contact, the cast and the locks. Nothing is written
 * until Save or Undo, and each writes one revision against the scene version
 * and revision this panel read.
 *
 * P05 · the same panel reviews proposals: the artist's own edit staged over a
 * frame range instead of saved, or a change an agent staged through server
 * MCP or WebMCP. Applying one writes one revision through the same save;
 * rejecting one writes none. Agents can stage but never apply.
 */
export default function ScenePerformancePanel({ sceneId, sceneVersion, sceneDirty, actor, instances, references, onToast, kept: keptDraft, onKeep, proposalSignal, onView }: {
  sceneId: string
  sceneVersion: number
  sceneDirty: boolean
  actor: SceneInstanceSummary
  instances: SceneInstanceSummary[]
  references: ReferenceSummary[]
  onToast: (message: string) => void
  /** This actor's unsaved draft from before another object was selected. */
  kept?: PerformanceDraft
  /** Hands the unsaved draft to the scene, or clears it once nothing is unsaved. */
  onKeep?: (instanceId: string, entry?: PerformanceDraft) => void
  /** Changes when an agent staged a proposal, so the list is read again. */
  proposalSignal?: number
  /** What this panel shows, for the browser tools: revision, range and unsaved state. */
  onView?: (view?: DirectorPerformanceView) => void
}) {
  const [summary, setSummary] = useState<ScenePerformanceSummary>()
  const [draft, setDraft] = useState<ScenePerformancePayloadV1>()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  const [loadError, setLoadError] = useState<string>()
  const saveKey = useRef<string | undefined>(undefined)
  const kept = useRef<{ draft?: ScenePerformancePayloadV1; summary?: ScenePerformanceSummary }>({})
  const frameInputs = useRef(new Map<string, HTMLInputElement>())
  const stash = useRef(keptDraft)
  kept.current = { draft, summary }
  const [proposals, setProposals] = useState<ScenePerformanceProposalSummary[]>([])
  const [proposalError, setProposalError] = useState<string>()
  const [deciding, setDeciding] = useState<string>()
  const [range, setRange] = useState<{ start: number; end: number }>()
  const [proposalNote, setProposalNote] = useState('')
  const stageKey = useRef<string | undefined>(undefined)

  const load = useCallback(async (keepEdits: boolean) => {
    setLoadError(undefined)
    try {
      const read = await studioApi.scenePerformance(sceneId, actor.id)
      const before = kept.current
      // Saving the scene can change what the performance reports, so an edit in
      // progress survives that refresh, but only while the revision it was
      // made on is still the newest. Anything newer replaces it: a draft laid
      // over someone else's revision would undo their change on the next save.
      const editing = keepEdits && before.draft && before.summary && before.summary.instanceId === read.instanceId
        && before.summary.revision === read.revision && before.summary.id === read.id
        && (before.summary.source !== 'Performance' || !samePerformance(before.draft, before.summary.payload))
      setSummary(read)
      // A draft kept from before another object was selected returns, if its revision is still the newest.
      const returning = keepEdits && !before.draft && stash.current
        && stash.current.performanceId === read.id && stash.current.revision === read.revision ? stash.current.draft : undefined
      const setAside = keepEdits && !editing && !returning && (stash.current !== undefined || (before.draft !== undefined && before.summary !== undefined
        && (before.summary.source !== 'Performance' || !samePerformance(before.draft, before.summary.payload))))
      stash.current = undefined
      if (returning) setDraft(returning)
      else if (!editing) {
        setDraft(read.source === 'Performance' ? read.payload : undefined)
        // Newer work replaced an unsaved draft: say so rather than lose it without a word.
        setError(setAside ? `Unsaved changes here were made on an older revision. ${read.source === 'Performance' ? `Revision ${read.revision}` : 'The clip binding'} is the newest, so they were set aside.` : undefined)
      }
      saveKey.current = undefined
    } catch (reason) {
      setSummary(undefined)
      setDraft(undefined)
      setLoadError(reason instanceof Error ? reason.message : 'The performance could not be read.')
    }
  }, [sceneId, actor.id])

  useEffect(() => { void load(true) }, [load, sceneVersion])

  const loadProposals = useCallback(async () => {
    try {
      setProposals(await studioApi.performanceProposals(sceneId, actor.id))
      setProposalError(undefined)
    } catch (reason) {
      setProposalError(reason instanceof Error ? reason.message : 'The proposals could not be read.')
    }
  }, [sceneId, actor.id])

  // Read again whenever what makes a proposal current may have moved: the scene, the revision, or an agent's new proposal.
  useEffect(() => { void loadProposals() }, [loadProposals, sceneVersion, summary?.revision, proposalSignal])

  // The range starts as the whole performance and stays inside it.
  const duration = draft?.durationFrames ?? summary?.payload.durationFrames
  useEffect(() => {
    if (duration === undefined) return
    setRange(current => current && current.end <= duration ? current : { start: 0, end: duration })
  }, [duration])

  const viewSending = draft && actor.clip ? normalizePerformance(withClipSpan(draft, actor.clip)) : undefined
  const viewDirty = Boolean(summary && viewSending && (summary.source !== 'Performance' || !samePerformance(viewSending, summary.payload)))
  // Until the artist chooses, the range is the whole performance, from the first render that shows it.
  const viewRange = range ?? (duration === undefined ? undefined : { start: 0, end: duration })
  const rangeStart = viewRange?.start
  const rangeEnd = viewRange?.end
  // The browser tools read and propose against exactly this: the revision on screen, this range, and no unsaved edits.
  useEffect(() => {
    if (!summary || rangeStart === undefined || rangeEnd === undefined) { onView?.(undefined); return }
    onView?.({
      instanceId: actor.id, sceneVersion: summary.sceneVersion, revision: summary.revision, payloadHash: summary.payloadHash,
      rangeStart, rangeEnd, dirty: viewDirty,
    })
  }, [onView, actor.id, summary, rangeStart, rangeEnd, viewDirty])
  useEffect(() => () => onView?.(undefined), [onView])

  // The scene keeps an unsaved draft for this actor, and asks before it is discarded.
  useEffect(() => {
    if (!summary) return
    const unsaved = draft && (summary.source !== 'Performance' || !samePerformance(draft, summary.payload))
    onKeep?.(actor.id, unsaved ? { performanceId: summary.id, revision: summary.revision, draft } : undefined)
  }, [draft, summary, actor.id, onKeep])

  if (loadError) return <section data-testid="scene-performance" aria-label="Performance">
    <h2>Performance</h2>
    <p className="model-note" role="status">{loadError}</p>
    {sceneDirty && <p className="model-note">Save the scene first: a performance follows the clip as the scene saved it.</p>}
  </section>
  if (!summary || !actor.clip) return <section data-testid="scene-performance" aria-label="Performance">
    <h2>Performance</h2><p className="model-note" role="status">Reading the performance…</p>
  </section>

  const clip = actor.clip
  const sending = draft ? normalizePerformance(withClipSpan(draft, clip)) : undefined
  const dirty = Boolean(sending && (summary.source !== 'Performance' || !samePerformance(sending, summary.payload)))
  const problems = draft ? draftProblems(draft, actor.id, instances) : []
  const others = instances.filter(instance => instance.id !== actor.id)
  const locked = (key: keyof PerformanceLocksV1) => isLocked(summary, key)
  const lockedNames = LOCKS.filter(lock => locked(lock.key)).map(lock => lock.label.toLowerCase())
  const lockTitle = `Locked in revision ${summary.revision}. Unlock it and save before changing it.`

  const change = (next: ScenePerformancePayloadV1) => {
    // A changed draft is a different save, so it gets a key of its own.
    saveKey.current = undefined
    setError(undefined)
    setDraft(next)
  }

  const save = async () => {
    if (!sending) return
    saveKey.current ??= crypto.randomUUID()
    setBusy(true); setError(undefined)
    try {
      const saved = await studioApi.saveScenePerformance(sceneId, actor.id, {
        expectedSceneVersion: sceneVersion, expectedRevision: summary.revision, idempotencyKey: saveKey.current, payload: sending,
      })
      saveKey.current = undefined
      setSummary(saved)
      setDraft(saved.payload)
      onToast(`${actor.name}'s performance saved as revision ${saved.revision}.`)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The performance could not be saved.')
    } finally { setBusy(false) }
  }

  const undo = async () => {
    setBusy(true); setError(undefined)
    try {
      const undone = await studioApi.undoScenePerformance(sceneId, actor.id, {
        expectedSceneVersion: sceneVersion, expectedRevision: summary.revision, idempotencyKey: crypto.randomUUID(),
      })
      setSummary(undone)
      setDraft(undone.payload)
      onToast(`Revision ${undone.history[0]?.restoresRevision ?? ''} restored as revision ${undone.revision}.`)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The undo could not be saved.')
    } finally { setBusy(false) }
  }

  const discard = () => { saveKey.current = undefined; setError(undefined); setDraft(summary.source === 'Performance' ? summary.payload : undefined) }

  const fitRange = sending ? changedRange(summary.payload, sending) : undefined
  const proposeRange = viewRange ?? { start: 0, end: summary.payload.durationFrames }
  const rangeIssue = rangeProblem(proposeRange.start, proposeRange.end, Math.max(summary.payload.durationFrames, sending?.durationFrames ?? 0))
  const lockIssue = sending && changesLocks(summary.payload, sending)
    ? 'A proposal cannot lock or unlock anything. Save a lock change on its own.' : undefined

  const changeRange = (next: { start: number; end: number }) => { stageKey.current = undefined; setRange(next) }

  // Stages this edit for review instead of saving it. The draft stays as it is until the proposal is applied or discarded.
  const propose = async () => {
    if (!sending || !summary.payloadHash) return
    stageKey.current ??= crypto.randomUUID()
    setBusy(true); setError(undefined)
    try {
      const staged = await studioApi.stagePerformanceProposal(sceneId, actor.id, {
        expectedSceneVersion: sceneVersion, expectedRevision: summary.revision, observedStateToken: summary.payloadHash,
        rangeStart: proposeRange.start, rangeEnd: proposeRange.end, rationale: proposalNote.trim(), idempotencyKey: stageKey.current, payload: sending,
      })
      stageKey.current = undefined
      setProposalNote('')
      // The edit now lives in the proposal; the panel returns to the saved revision.
      setDraft(summary.source === 'Performance' ? summary.payload : undefined)
      saveKey.current = undefined
      await loadProposals()
      onToast(`Proposal staged for frames ${staged.rangeStart}–${staged.rangeEnd}. Nothing is saved until you apply it.`)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The proposal could not be staged.')
    } finally { setBusy(false) }
  }

  const decide = async (proposal: ScenePerformanceProposalSummary, apply: boolean) => {
    setDeciding(proposal.id); setProposalError(undefined)
    try {
      if (apply) {
        const applied = await studioApi.applyPerformanceProposal(proposal.id)
        await load(false)
        onToast(`Proposal applied as revision ${applied.appliedRevision}.`)
      } else {
        await studioApi.rejectPerformanceProposal(proposal.id)
        onToast('Proposal rejected. Nothing was written.')
      }
    } catch (reason) {
      setProposalError(reason instanceof Error ? reason.message : 'That decision could not be saved.')
    } finally {
      setDeciding(undefined)
      await loadProposals()
    }
  }

  const ordered = proposalsInReviewOrder(proposals)
  const open = ordered.filter(proposal => proposal.state === 'Pending' || proposal.state === 'Stale')
  const decided = ordered.filter(proposal => proposal.state !== 'Pending' && proposal.state !== 'Stale')
  const applyBlocked = dirty ? 'Save or discard your own changes before applying a proposal.'
    : sceneDirty ? 'Save the scene before applying a proposal.' : undefined
  const proposalCard = (proposal: ScenePerformanceProposalSummary) => <li key={proposal.id} data-testid={`performance-proposal-${proposal.id}`}
    data-state={proposal.state} data-origin={proposal.origin} className="performance-proposal">
    <strong>{proposalHeadline(proposal)}</strong>
    <small>{proposalOriginLabel(proposal.origin)} · {proposalStateLabel(proposal)}</small>
    {proposal.rationale && <p className="performance-proposal-why"><small>Why</small> {proposal.rationale}</p>}
    {proposal.diff.changes.length > 1 && <ul className="performance-proposal-changes">{proposal.diff.changes.map(line => <li key={line}>{line}</li>)}</ul>}
    <DiffRows title="Beats" items={proposal.diff.events} />
    <DiffRows title="Contacts" items={proposal.diff.contacts} />
    <DiffRows title="Clip span" items={proposal.diff.spans} />
    <p className="model-note" data-testid="performance-proposal-locks">{preservedLocksLine(proposal.diff.preservedLocks)}</p>
    <p className="model-note">{proposal.diff.unchangedOutsideRange
      ? `Nothing outside frames ${proposal.rangeStart}–${proposal.rangeEnd} changes.`
      : `Changes reach outside frames ${proposal.rangeStart}–${proposal.rangeEnd}.`}</p>
    {proposal.state === 'Stale' && proposal.staleReason && <p className="model-note" role="status">{proposal.staleReason}</p>}
    {(proposal.state === 'Pending' || proposal.state === 'Stale') && <div className="scene-placement-actions">
      <button type="button" className="primary" data-testid="performance-proposal-apply"
        disabled={proposal.state !== 'Pending' || deciding !== undefined || busy || applyBlocked !== undefined}
        title={proposal.state === 'Stale' ? 'Its revision is no longer the newest. Ask for a new proposal or make the change yourself.' : applyBlocked}
        onClick={() => void decide(proposal, true)}>{proposal.state === 'Stale' ? 'Stale · cannot apply' : `Apply as revision ${summary.revision + 1}`}</button>
      <button type="button" data-testid="performance-proposal-reject" disabled={deciding !== undefined || busy}
        onClick={() => void decide(proposal, false)}>Reject</button>
    </div>}
  </li>

  const span = sending?.spans[0]
  return <section data-testid="scene-performance" aria-label="Performance" data-revision={summary.revision} data-source={summary.source}>
    <h2>Performance</h2>
    <p className="model-note" data-testid="performance-status" role="status">{performanceStatus(summary, dirty)}</p>
    {summary.source === 'Performance' && summary.findings.length > 0 && <ul className="performance-findings" data-testid="performance-findings">
      {summary.findings.map(finding => <li key={finding}>{finding}</li>)}
    </ul>}

    {!draft && <>
      <p className="model-note">{actor.name} plays {clip.clipName} as a single span. A performance adds named beats, a held contact, who the actor is and locks, and keeps every saved change as a revision.</p>
      <button type="button" data-testid="performance-start" onClick={() => change(startPerformance(summary.payload))}>Start a performance</button>
    </>}

    {draft && span && <>
      <div className="performance-track" role="group" aria-label="Performance track" data-testid="performance-track">
        <div className="performance-span">
          <strong>{span.clipName}</strong>
          <small>{span.sourceIn.toFixed(2)}–{span.sourceOut.toFixed(2)} s · frames 0–{draft.durationFrames}{span.loop ? ' · loops' : ''}</small>
        </div>
        <div className="performance-lane">
        {draft.contacts.map(contact => <div key={contact.id} className="performance-contact-bar" aria-hidden="true"
          style={{ left: pinPosition(contact.startFrame, draft.durationFrames), width: `calc(${pinPosition(contact.endFrame, draft.durationFrames)} - ${pinPosition(contact.startFrame, draft.durationFrames)})` }} />)}
        {draft.events.map(beat => <button key={beat.id} type="button" className="performance-pin" data-frame={beat.frame}
          // Neighbouring beats take turns on three rows, so close beats stay apart enough to touch.
          style={{ left: pinPosition(beat.frame, draft.durationFrames), '--row': pinRow(draft.events, beat.id) } as CSSProperties}
          disabled={locked('timing')} title={locked('timing') ? lockTitle : beat.name}
          aria-label={`${beat.name}, frame ${beat.frame}. Arrow keys move it one frame, with Shift ten.`}
          onClick={() => frameInputs.current.get(beat.id)?.focus()}
          onKeyDown={event => {
            if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return
            event.preventDefault()
            change(nudgeBeat(draft, beat.id, (event.key === 'ArrowLeft' ? -1 : 1) * (event.shiftKey ? 10 : 1)))
          }}>{beat.name}</button>)}
        </div>
      </div>

      <div className="scene-vector">
        <span>Timeline</span>
        <div>
          <label>Frames<input type="number" min={1} max={2400} step={1} aria-label="Performance length in frames" value={draft.durationFrames}
            disabled={locked('timing')} title={locked('timing') ? lockTitle : undefined}
            onChange={event => change({ ...draft, durationFrames: Math.max(1, Math.round(Number(event.target.value) || 1)) })} /></label>
          <label>Rate<input type="text" aria-label="Performance frame rate" value={`${draft.framesPerSecond} fps`} readOnly /></label>
        </div>
      </div>

      <table className="performance-sheet" aria-label="Timing sheet" data-testid="performance-sheet">
        <thead><tr><th scope="col">Beat</th><th scope="col">Frame</th><th scope="col">Time</th><th scope="col"><span className="sr-only">Remove</span></th></tr></thead>
        <tbody>
          {draft.events.map((beat, index) => <tr key={beat.id}>
            <td><input aria-label={`Beat ${index + 1} name`} maxLength={60} value={beat.name}
              onChange={event => change(editBeat(draft, beat.id, { name: event.target.value }))} /></td>
            <td><input type="number" min={0} max={draft.durationFrames} step={1} aria-label={`${beat.name || `Beat ${index + 1}`} frame`} value={beat.frame}
              ref={element => { if (element) frameInputs.current.set(beat.id, element); else frameInputs.current.delete(beat.id) }}
              disabled={locked('timing')} title={locked('timing') ? lockTitle : undefined}
              onChange={event => change(editBeat(draft, beat.id, { frame: Number(event.target.value) }))} /></td>
            <td>{frameSeconds(beat.frame, draft.framesPerSecond)}</td>
            <td><button type="button" className="icon-button" aria-label={`Remove ${beat.name || `beat ${index + 1}`}`} disabled={locked('timing')}
              onClick={() => change(removeBeat(draft, beat.id))}>×</button></td>
          </tr>)}
        </tbody>
      </table>
      <button type="button" data-testid="performance-add-beat" disabled={locked('timing')} onClick={() => change(addBeat(draft))}>Add beat</button>

      <fieldset className="performance-contacts" data-testid="performance-contacts">
        <legend>Held contact</legend>
        {draft.contacts.map(contact => <div key={contact.id} className="performance-contact" data-testid={`performance-contact-${contact.id}`}>
          <label>Held by<select aria-label="Contact held by" value={contact.effector} disabled={locked('propAnchors')}
            onChange={event => change(editContact(draft, contact.id, { effector: event.target.value as PerformanceEffector }, instances))}>
            {EFFECTORS.map(effector => <option key={effector.id} value={effector.id}>{effector.label}</option>)}
          </select></label>
          <label>Holds<select aria-label="Contact holds" value={contact.propInstanceId} disabled={locked('propAnchors')}
            onChange={event => change(editContact(draft, contact.id, { propInstanceId: event.target.value }, instances))}>
            {others.map(instance => <option key={instance.id} value={instance.id}>{instance.name}{instance.assetId ? ` · revision ${instance.revisionNumber}` : ' · stand-in'}</option>)}
            {!others.some(instance => instance.id === contact.propInstanceId) && <option value={contact.propInstanceId}>An object no longer in the scene</option>}
          </select></label>
          <div className="scene-vector">
            <span>Point on it (metres, in its own space)</span>
            <div>{axes.map((axis, index) => <label key={axis}>{axis}
              <input type="number" step={0.01} aria-label={`Contact point ${axis}`} value={contact.localTarget[index]} disabled={locked('propAnchors')}
                onChange={event => change(editContact(draft, contact.id, { localTarget: contact.localTarget.map((value, position) => position === index ? Number(event.target.value) : value) }, instances))} />
            </label>)}</div>
          </div>
          <div className="scene-vector">
            <span>Held over frames</span>
            <div>
              <label>From<input type="number" min={0} max={draft.durationFrames} step={1} aria-label="Contact from frame" value={contact.startFrame} disabled={locked('contactWindows')}
                onChange={event => change(editContact(draft, contact.id, { startFrame: Number(event.target.value) }, instances))} /></label>
              <label>To<input type="number" min={0} max={draft.durationFrames} step={1} aria-label="Contact to frame" value={contact.endFrame} disabled={locked('contactWindows')}
                onChange={event => change(editContact(draft, contact.id, { endFrame: Number(event.target.value) }, instances))} /></label>
              <label>Tolerance (mm)<input type="number" min={1} max={100} step={1} aria-label="Contact tolerance" value={contact.toleranceMm} disabled={locked('propAnchors')}
                onChange={event => change(editContact(draft, contact.id, { toleranceMm: Number(event.target.value) }, instances))} /></label>
            </div>
          </div>
          {anchorIsStale(contact, instances) && <p className="model-note" role="status">This point was chosen on another revision of that object. Choose it again on the one the scene holds.</p>}
          <button type="button" disabled={locked('propAnchors') || locked('contactWindows')} onClick={() => change(removeContact(draft, contact.id))}>
            Remove {effectorLabel(contact.effector).toLowerCase()} contact</button>
        </div>)}
        <button type="button" data-testid="performance-add-contact" disabled={others.length === 0 || locked('propAnchors') || locked('contactWindows')}
          onClick={() => change(addContact(draft, actor.id, instances))}>{draft.contacts.length ? 'Add another contact' : 'Add a held contact'}</button>
        {others.length === 0 && <p className="model-note">A contact holds another object in this scene. Add the prop first.</p>}
      </fieldset>

      <div className="scene-cast" role="group" aria-label="Performance cast">
        <label>Who it is<select aria-label="Performance identity" value={draft.cast.identityMode} disabled={locked('casting')}
          onChange={event => change({ ...draft, cast: { ...draft.cast, identityMode: event.target.value } })}>
          {IDENTITY_MODES.map(mode => <option key={mode} value={mode}>{mode}</option>)}
        </select></label>
        {draft.cast.identityMode === 'Exact character' && <label>Character<select aria-label="Performance character" value={draft.cast.characterReferenceId ?? ''} disabled={locked('casting')}
          onChange={event => change({ ...draft, cast: { ...draft.cast, characterReferenceId: event.target.value || null } })}>
          <option value="">{castCharacters(references).length ? 'Choose character…' : 'No characters in this project yet'}</option>
          {castCharacters(references).map(reference => <option key={reference.id} value={reference.id}>{reference.name} · v{reference.version}</option>)}
        </select></label>}
        <label>Appearance / role<select aria-label="Performance appearance" value={draft.cast.wardrobeReferenceId ?? ''} disabled={locked('casting')}
          onChange={event => change({ ...draft, cast: { ...draft.cast, wardrobeReferenceId: event.target.value || null } })}>
          <option value="">Use shot direction</option>
          {castAppearances(references).map(reference => <option key={reference.id} value={reference.id}>{reference.name} · v{reference.version}</option>)}
        </select></label>
        <small>The cast stays with the performance when a stand-in is replaced by a model.</small>
      </div>

      <fieldset className="performance-locks" data-testid="performance-locks">
        <legend>Locks</legend>
        {LOCKS.map(lock => <label key={lock.key} className="scene-check">
          <input type="checkbox" aria-label={`Lock ${lock.label.toLowerCase()}`} checked={draft.locks[lock.key]}
            onChange={event => change({ ...draft, locks: { ...draft.locks, [lock.key]: event.target.checked } })} />
          {lock.label} <small>{lock.holds}</small>
        </label>)}
        <p className="model-note">{lockedNames.length
          ? `Locked in revision ${summary.revision}: ${lockedNames.join(', ')}. To change one, unlock it and save that first.`
          : 'A lock holds its part still. Changing a locked part takes a save that unlocks it first.'}</p>
      </fieldset>

      <label>Note<textarea aria-label="Performance note" maxLength={600} rows={2} value={draft.rationale}
        onChange={event => change({ ...draft, rationale: event.target.value })} /></label>

      {problems.length > 0 && <ul className="performance-problems" data-testid="performance-problems" role="status">
        {problems.map(problem => <li key={problem}>{problem}</li>)}
      </ul>}
      {sceneDirty && <p className="model-note" role="status">Save the scene first: a performance follows the clip as the scene saved it.</p>}
      {error && <p className="form-error" role="alert" data-testid="performance-error">{error}</p>}

      <div className="scene-placement-actions">
        <button type="button" className="primary" data-testid="performance-save" disabled={busy || !dirty || problems.length > 0 || sceneDirty} onClick={() => void save()}>
          {summary.source === 'Performance' ? 'Save performance' : 'Save as revision 1'}</button>
        <button type="button" data-testid="performance-undo" disabled={busy || dirty || summary.undoRestores == null} onClick={() => void undo()}
          title={summary.undoRestores == null ? undefined : `Writes revision ${summary.revision + 1} with the content of revision ${summary.undoRestores}.`}>
          {summary.undoRestores == null ? 'Undo' : `Undo · restore revision ${summary.undoRestores}`}</button>
        <button type="button" disabled={busy || !dirty} onClick={discard}>Discard changes</button>
        {error && <button type="button" data-testid="performance-reopen" onClick={() => void load(false)}>Reopen the newest revision</button>}
      </div>

      <fieldset className="performance-propose" data-testid="performance-propose-range">
        <legend>Propose instead of saving</legend>
        <p className="model-note">Stage this edit for review over a frame range. It writes no revision until it is applied, and nothing outside the range may change.</p>
        <div className="scene-vector">
          <span>Frames</span>
          <div>
            <label>From<input type="number" min={0} max={draft.durationFrames} step={1} aria-label="Proposal range from frame" value={proposeRange.start}
              onChange={event => changeRange({ start: Math.round(Number(event.target.value) || 0), end: proposeRange.end })} /></label>
            <label>To<input type="number" min={0} max={draft.durationFrames} step={1} aria-label="Proposal range to frame" value={proposeRange.end}
              onChange={event => changeRange({ start: proposeRange.start, end: Math.round(Number(event.target.value) || 0) })} /></label>
          </div>
        </div>
        <label>Why<input type="text" maxLength={600} aria-label="Proposal note" value={proposalNote} placeholder="Optional, shown with the proposal"
          onChange={event => { stageKey.current = undefined; setProposalNote(event.target.value) }} /></label>
        {rangeIssue && <p className="model-note" role="status">{rangeIssue}</p>}
        {lockIssue && <p className="model-note" role="status">{lockIssue}</p>}
        <div className="scene-placement-actions">
          <button type="button" data-testid="performance-fit-range" disabled={busy || !fitRange}
            onClick={() => fitRange && changeRange({ start: fitRange[0], end: fitRange[1] })}>Fit range to my changes</button>
          <button type="button" data-testid="performance-propose" disabled={busy || !dirty || problems.length > 0 || sceneDirty || !summary.payloadHash || Boolean(rangeIssue) || Boolean(lockIssue)}
            onClick={() => void propose()}>Propose instead of save</button>
        </div>
      </fieldset>
    </>}

    <section className="performance-proposals" data-testid="performance-proposals" aria-label="Proposals">
      <h3>Proposals{open.length ? ` · ${open.length} to review` : ''}</h3>
      {proposalError && <p className="form-error" role="alert" data-testid="performance-proposal-error">{proposalError}</p>}
      {open.length === 0 && <p className="model-note" data-testid="performance-proposals-empty">Nothing to review. A proposal, yours or an agent's, waits here until you apply or reject it.</p>}
      {open.length > 0 && <ul className="performance-proposal-list">{open.map(proposalCard)}</ul>}
      {decided.length > 0 && <details className="performance-history" data-testid="performance-proposals-decided">
        <summary>Decided · {decided.length}</summary>
        <ul className="performance-proposal-list">{decided.map(proposalCard)}</ul>
      </details>}
    </section>

    {summary.history.length > 0 && <details className="performance-history" data-testid="performance-history">
      <summary>History · {summary.history.length} revision{summary.history.length === 1 ? '' : 's'}</summary>
      <ol>
        {summary.history.map(entry => <li key={entry.revision}>
          <strong>Revision {entry.revision}</strong>{entry.kind === 'Undo' ? ` · undo, restoring revision ${entry.restoresRevision}` : ''}
          <span>{entry.changes.join(' ')}</span>
        </li>)}
      </ol>
    </details>}
  </section>
}
