import type {
  PerformanceContactV1,
  PerformanceEffector,
  PerformanceEventV1,
  PerformanceLocksV1,
  PerformanceSpanV1,
  SceneClipBindingSummary,
  SceneInstanceSummary,
  ScenePerformancePayloadV1,
  ScenePerformanceSummary,
} from './types'

/**
 * P02 · an actor's performance in the scene inspector.
 *
 * The draft is the payload the service stores. Only Save and Undo write a
 * revision; everything here is pure so the panel shows exactly what a save
 * would send. In this build the one span is always the actor's saved clip
 * binding over the whole timeline, so it is rebuilt from the scene rather than
 * edited.
 */
export const PERFORMANCE_SCHEMA = 'framewright.performance/1'

export const EFFECTORS: readonly { id: PerformanceEffector; label: string }[] = [
  { id: 'RightHand', label: 'Right hand' },
  { id: 'LeftHand', label: 'Left hand' },
  { id: 'RightFoot', label: 'Right foot' },
  { id: 'LeftFoot', label: 'Left foot' },
]

/** The locks, each with what it holds still. Camera guards the scene; the rest guard this payload. */
export const LOCKS: readonly { key: keyof PerformanceLocksV1; label: string; holds: string }[] = [
  { key: 'timing', label: 'Timing', holds: 'beats, duration and the clip' },
  { key: 'contactWindows', label: 'Contact windows', holds: 'when each contact starts and ends' },
  { key: 'propAnchors', label: 'Prop anchors', holds: 'what each contact holds, and where' },
  { key: 'camera', label: 'Camera', holds: "the scene's camera" },
  { key: 'casting', label: 'Casting', holds: 'who the actor is' },
]

export const NO_LOCKS: PerformanceLocksV1 = { contactWindows: false, propAnchors: false, camera: false, timing: false, casting: false }

export function effectorLabel(effector: PerformanceEffector | string) {
  return EFFECTORS.find(item => item.id === effector)?.label ?? effector
}

export function frameSeconds(frame: number, framesPerSecond: number) {
  return `${(frame / framesPerSecond).toFixed(2)} s`
}

/** Where a frame sits along the track, as a CSS percentage. */
export function pinPosition(frame: number, durationFrames: number) {
  return `${((Math.min(Math.max(frame, 0), durationFrames) / Math.max(durationFrames, 1)) * 100).toFixed(2)}%`
}

/** Which of three rows a beat's pin sits on: neighbours in time alternate, so close beats do not cover each other. */
export function pinRow(events: readonly PerformanceEventV1[], id: string) {
  const order = [...events].sort((a, b) => a.frame - b.frame || (a.id < b.id ? -1 : 1)).findIndex(event => event.id === id)
  return Math.max(order, 0) % 3
}

const clampFrame = (frame: number, durationFrames: number) => Math.min(Math.max(Math.round(Number.isFinite(frame) ? frame : 0), 0), durationFrames)

/** The span the scene's saved clip binding makes over the whole performance. */
export function spanFromClip(clip: SceneClipBindingSummary, durationFrames: number, id = 'clip'): PerformanceSpanV1 {
  return {
    id, clipAssetId: clip.clipAssetId, clipName: clip.clipName,
    sourceIn: clip.start, sourceOut: clip.end, speed: clip.speed, loop: clip.loop,
    rootMotion: clip.rootMotion, motionVersion: clip.motionVersion ?? 1,
    startFrame: 0, endFrame: durationFrames,
  }
}

/** The draft with its span rebuilt from the actor's saved clip, as a save sends it. */
export function withClipSpan(draft: ScenePerformancePayloadV1, clip: SceneClipBindingSummary): ScenePerformancePayloadV1 {
  return { ...draft, spans: [spanFromClip(clip, draft.durationFrames, draft.spans[0]?.id ?? 'clip')] }
}

/** The payload in the order the service stores it: beats by frame then name, contacts by start then id. */
export function normalizePerformance(payload: ScenePerformancePayloadV1): ScenePerformancePayloadV1 {
  const cast = payload.cast
  const mode = cast.identityMode?.trim() || 'Unique person'
  return {
    schema: payload.schema,
    framesPerSecond: payload.framesPerSecond,
    durationFrames: payload.durationFrames,
    spans: payload.spans.map(span => ({ ...span })),
    events: payload.events
      .map(event => ({ id: event.id.trim(), name: event.name.trim(), frame: event.frame }))
      .sort((a, b) => a.frame - b.frame || (a.name < b.name ? -1 : a.name > b.name ? 1 : 0)),
    contacts: payload.contacts
      .map(contact => ({ ...contact, localTarget: contact.localTarget.map(value => Math.round(value * 1e6) / 1e6) }))
      .sort((a, b) => a.startFrame - b.startFrame || (a.id < b.id ? -1 : a.id > b.id ? 1 : 0)),
    cast: {
      identityMode: mode,
      characterReferenceId: mode === 'Exact character' ? cast.characterReferenceId?.trim() || null : null,
      wardrobeReferenceId: cast.wardrobeReferenceId?.trim() || null,
    },
    locks: { ...payload.locks },
    rationale: payload.rationale.trim(),
  }
}

/** Whether two payloads would store the same content. */
export function samePerformance(a: ScenePerformancePayloadV1, b: ScenePerformancePayloadV1) {
  return JSON.stringify(normalizePerformance(a)) === JSON.stringify(normalizePerformance(b))
}

/** A new performance drafted from the read-only projection of the actor's clip. */
export function startPerformance(projection: ScenePerformancePayloadV1): ScenePerformancePayloadV1 {
  return { ...projection, events: [], contacts: [], locks: { ...NO_LOCKS }, rationale: '' }
}

const nextId = (prefix: string, taken: readonly string[]) => {
  let index = taken.length + 1
  while (taken.includes(`${prefix}-${index}`)) index++
  return `${prefix}-${index}`
}

export function addBeat(draft: ScenePerformancePayloadV1, frame?: number): ScenePerformancePayloadV1 {
  const id = nextId('beat', draft.events.map(event => event.id))
  let number = draft.events.length + 1
  while (draft.events.some(event => event.name.toLowerCase() === `beat ${number}`)) number++
  const at = clampFrame(frame ?? Math.round(draft.durationFrames / 2), draft.durationFrames)
  return { ...draft, events: [...draft.events, { id, name: `Beat ${number}`, frame: at }] }
}

export function editBeat(draft: ScenePerformancePayloadV1, id: string, change: Partial<Omit<PerformanceEventV1, 'id'>>): ScenePerformancePayloadV1 {
  return {
    ...draft,
    events: draft.events.map(event => event.id !== id ? event : {
      ...event,
      ...(change.name !== undefined ? { name: change.name } : {}),
      ...(change.frame !== undefined ? { frame: clampFrame(change.frame, draft.durationFrames) } : {}),
    }),
  }
}

/** Moves a beat by whole frames, held inside the timeline: the arrow keys on a pin. */
export function nudgeBeat(draft: ScenePerformancePayloadV1, id: string, frames: number) {
  const beat = draft.events.find(event => event.id === id)
  return beat ? editBeat(draft, id, { frame: beat.frame + frames }) : draft
}

export function removeBeat(draft: ScenePerformancePayloadV1, id: string): ScenePerformancePayloadV1 {
  return { ...draft, events: draft.events.filter(event => event.id !== id) }
}

/** A right-hand contact on the first other object in the scene, over the grip beats if there are any. */
export function addContact(draft: ScenePerformancePayloadV1, actorId: string, instances: readonly SceneInstanceSummary[]): ScenePerformancePayloadV1 {
  const prop = instances.find(instance => instance.id !== actorId)
  if (!prop) return draft
  const first = draft.events[0]?.frame ?? 0
  const contact: PerformanceContactV1 = {
    id: nextId('contact', draft.contacts.map(item => item.id)), effector: 'RightHand',
    propInstanceId: prop.id, propAssetId: prop.assetId,
    localTarget: [0, 1, 0], startFrame: first, endFrame: Math.min(first + 12, draft.durationFrames), toleranceMm: 10,
  }
  return { ...draft, contacts: [...draft.contacts, contact] }
}

export function editContact(
  draft: ScenePerformancePayloadV1, id: string, change: Partial<Omit<PerformanceContactV1, 'id'>>, instances: readonly SceneInstanceSummary[],
): ScenePerformancePayloadV1 {
  return {
    ...draft,
    contacts: draft.contacts.map(contact => {
      if (contact.id !== id) return contact
      const next = { ...contact, ...change }
      // Choosing another object chooses the point on the revision the scene holds for it.
      if (change.propInstanceId !== undefined) next.propAssetId = instances.find(instance => instance.id === change.propInstanceId)?.assetId ?? null
      if (change.startFrame !== undefined) next.startFrame = clampFrame(change.startFrame, draft.durationFrames)
      if (change.endFrame !== undefined) next.endFrame = clampFrame(change.endFrame, draft.durationFrames)
      return next
    }),
  }
}

export function removeContact(draft: ScenePerformancePayloadV1, id: string): ScenePerformancePayloadV1 {
  return { ...draft, contacts: draft.contacts.filter(contact => contact.id !== id) }
}

/** A contact whose prop was re-pinned since its point was chosen: the point means something else now. */
export function anchorIsStale(contact: PerformanceContactV1, instances: readonly SceneInstanceSummary[]) {
  const prop = instances.find(instance => instance.id === contact.propInstanceId)
  return !prop || (prop.assetId ?? null) !== (contact.propAssetId ?? null)
}

/**
 * What the service would refuse in this draft, said before Save rather than
 * after: beats outside the timeline or sharing a name, a contact holding the
 * actor itself, ending before it starts, or one hand holding two places.
 */
export function draftProblems(draft: ScenePerformancePayloadV1, actorId: string, instances: readonly SceneInstanceSummary[]): string[] {
  const problems: string[] = []
  if (!Number.isInteger(draft.durationFrames) || draft.durationFrames < 1 || draft.durationFrames > 2400)
    problems.push('The performance lasts 1 to 2400 frames.')
  const names = new Set<string>()
  for (const beat of draft.events) {
    const name = beat.name.trim()
    if (!name) problems.push('Every beat needs a name.')
    else if (names.has(name.toLowerCase())) problems.push(`Two beats are called ${name}.`)
    names.add(name.toLowerCase())
    if (beat.frame > draft.durationFrames) problems.push(`${name || 'A beat'} at frame ${beat.frame} is past the end.`)
  }
  for (const contact of draft.contacts) {
    const label = effectorLabel(contact.effector)
    if (contact.propInstanceId === actorId) problems.push(`${label} must hold another object, not the actor.`)
    else if (!instances.some(instance => instance.id === contact.propInstanceId)) problems.push(`${label} holds an object that is not in this scene.`)
    else if (anchorIsStale(contact, instances)) problems.push(`${label}'s point was chosen on another revision of that object. Choose it again.`)
    if (contact.endFrame < contact.startFrame) problems.push(`${label}'s contact ends before it starts.`)
    if (contact.localTarget.some(value => !Number.isFinite(value))) problems.push(`${label}'s point needs three numbers.`)
  }
  for (const effector of EFFECTORS) {
    const held = draft.contacts.filter(contact => contact.effector === effector.id).sort((a, b) => a.startFrame - b.startFrame)
    for (let index = 1; index < held.length; index++)
      if (held[index].startFrame <= held[index - 1].endFrame) problems.push(`${effector.label} would hold two places at once from frame ${held[index].startFrame}.`)
  }
  if (draft.cast.identityMode === 'Exact character' && !draft.cast.characterReferenceId) problems.push('Choose the character this actor is.')
  return problems
}

/** The status line above the track. */
export function performanceStatus(summary: ScenePerformanceSummary | undefined, dirty: boolean) {
  if (!summary) return 'Reading the performance…'
  if (summary.source !== 'Performance') return dirty ? 'New performance · not saved yet' : 'No performance yet · the clip plays as one span'
  return dirty ? `Revision ${summary.revision} · unsaved changes` : `Revision ${summary.revision} · saved`
}

/** Whether the head revision's lock holds this part still. A lock comes off only in a revision of its own. */
export function isLocked(summary: ScenePerformanceSummary | undefined, key: keyof PerformanceLocksV1) {
  return summary?.source === 'Performance' && summary.payload.locks[key]
}
