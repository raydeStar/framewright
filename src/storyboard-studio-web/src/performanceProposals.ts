import type {
  PerformanceContactV1,
  ScenePerformancePayloadV1,
  ScenePerformanceProposalSummary,
} from './types'

/**
 * P05 · a proposal for one actor's performance, as the Performance panel shows
 * it. The service decides what a proposal may change and writes the diff;
 * everything here only presents it, or helps the artist choose a range the
 * service will accept.
 */

const ORIGINS: Record<string, string> = {
  manual: 'You, in this panel',
  mcp: 'Agent · server MCP',
  webmcp: 'Browser agent · WebMCP',
}

/** Who staged a proposal, in words. An unknown origin is shown as it is, never dressed up as one of these. */
export function proposalOriginLabel(origin: string) {
  return ORIGINS[origin] ?? origin
}

/** Where a proposal stands, in words. */
export function proposalStateLabel(proposal: Pick<ScenePerformanceProposalSummary, 'state' | 'appliedRevision' | 'baseRevision'>) {
  switch (proposal.state) {
    case 'Pending': return `Waiting for review · made on revision ${proposal.baseRevision}`
    case 'Applied': return `Applied as revision ${proposal.appliedRevision ?? proposal.baseRevision + 1}`
    case 'Rejected': return 'Rejected · nothing was written'
    case 'Stale': return `Stale · made on revision ${proposal.baseRevision}, which is no longer the newest`
    default: return proposal.state
  }
}

/** Waiting and stale proposals first, since they still ask for a decision; newest first within each. */
export function proposalsInReviewOrder<T extends Pick<ScenePerformanceProposalSummary, 'state' | 'createdAt' | 'id'>>(proposals: readonly T[]): T[] {
  const rank = (state: string) => state === 'Pending' ? 0 : state === 'Stale' ? 1 : 2
  return [...proposals].sort((a, b) => rank(a.state) - rank(b.state) || b.createdAt.localeCompare(a.createdAt) || (a.id < b.id ? -1 : 1))
}

/** Why a range cannot bind a proposal, or undefined when it can. */
export function rangeProblem(start: number, end: number, durationFrames: number) {
  if (!Number.isInteger(start) || !Number.isInteger(end)) return 'A range runs between whole frames.'
  if (start < 0 || end > durationFrames) return `A range runs inside frames 0 to ${durationFrames}.`
  if (end < start) return 'A range starts at or before the frame it ends on.'
  return undefined
}

const sameHold = (a: PerformanceContactV1, b: PerformanceContactV1) =>
  a.effector === b.effector && a.propInstanceId === b.propInstanceId && a.propAssetId === b.propAssetId
  && a.toleranceMm === b.toleranceMm && a.localTarget.length === b.localTarget.length && a.localTarget.every((value, index) => value === b.localTarget[index])

const sameJson = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b)

/**
 * The smallest range that holds every frame the edit touches, by the rule the
 * service applies: a beat touches its old and new frame; a contact touches its
 * whole window when what or where it holds changes, and only its moved edges
 * when just its window moves; the rate, length, clip span, cast and note touch
 * every frame. Undefined when nothing changed.
 */
export function changedRange(before: ScenePerformancePayloadV1, after: ScenePerformancePayloadV1): [number, number] | undefined {
  const frames: number[] = []
  const whole = Math.max(before.durationFrames, after.durationFrames)
  if (before.framesPerSecond !== after.framesPerSecond || before.durationFrames !== after.durationFrames
    || !sameJson(before.spans, after.spans) || !sameJson(before.cast, after.cast) || before.rationale !== after.rationale) frames.push(0, whole)

  const oldBeats = new Map(before.events.map(event => [event.id, event]))
  const newBeats = new Map(after.events.map(event => [event.id, event]))
  for (const id of new Set([...oldBeats.keys(), ...newBeats.keys()])) {
    const was = oldBeats.get(id)
    const now = newBeats.get(id)
    if (was && now && was.frame === now.frame && was.name === now.name) continue
    if (was) frames.push(was.frame)
    if (now) frames.push(now.frame)
  }

  const oldContacts = new Map(before.contacts.map(contact => [contact.id, contact]))
  const newContacts = new Map(after.contacts.map(contact => [contact.id, contact]))
  for (const id of new Set([...oldContacts.keys(), ...newContacts.keys()])) {
    const was = oldContacts.get(id)
    const now = newContacts.get(id)
    if (!was || !now) { const only = (was ?? now)!; frames.push(only.startFrame, only.endFrame); continue }
    if (!sameHold(was, now)) { frames.push(was.startFrame, was.endFrame, now.startFrame, now.endFrame); continue }
    if (was.startFrame !== now.startFrame) frames.push(was.startFrame, now.startFrame)
    if (was.endFrame !== now.endFrame) frames.push(was.endFrame, now.endFrame)
  }
  return frames.length ? [Math.min(...frames), Math.max(...frames)] : undefined
}

/** True when the locks differ: a proposal cannot change them, so the panel says so before the service has to. */
export function changesLocks(before: ScenePerformancePayloadV1, after: ScenePerformancePayloadV1) {
  return !sameJson(before.locks, after.locks)
}

/** One line naming what the proposal does, for the list and for a toast. */
export function proposalHeadline(proposal: Pick<ScenePerformanceProposalSummary, 'diff' | 'rangeStart' | 'rangeEnd'>) {
  const changes = proposal.diff.changes
  const what = changes.length === 0 ? 'No change' : changes.length === 1 ? changes[0].replace(/\.$/, '') : `${changes.length} changes`
  return `${what} · frames ${proposal.rangeStart}–${proposal.rangeEnd}`
}

/** The locks a proposal leaves held, in words. */
export function preservedLocksLine(preserved: readonly string[]) {
  return preserved.length ? `Keeps every locked value: ${preserved.join(', ')}.` : 'Nothing is locked on the revision it was made on.'
}
