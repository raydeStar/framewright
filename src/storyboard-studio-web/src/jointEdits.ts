import type { CharacterPlacedJoint, Triple } from './types'

/** Where a person put joints, by role. A joint that is not here is where the rig already has it. */
export type Places = Record<string, Triple>
export interface JointHistory { past: Places[]; places: Places; future: Places[]; /** What it was before the drag that is under way. */ before?: Places }

/** Less than this is a hand that shook, not a correction. The service draws the same line. */
const LEAST = 0.0005
export const NOTHING_MOVED: JointHistory = { past: [], places: {}, future: [] }
const plus = (a: Triple, b: Triple, times = 1): Triple => [a[0] + b[0] * times, a[1] + b[1] * times, a[2] + b[2] * times]
const size = (a: Triple) => Math.hypot(...a)

export const otherSide = (role: string) => role.startsWith('left') ? `right${role.slice(4)}` : role.startsWith('right') ? `left${role.slice(5)}` : undefined
/** How far a joint is from where the rig has it, in metres. */
export const movedBy = (joint: CharacterPlacedJoint, places: Places) => places[joint.role] ? size(plus(places[joint.role], joint.position, -1)) : 0

/** A joint put somewhere, and its twin moved the same way on the other side when asked, from wherever each was before. */
export function placed(joints: CharacterPlacedJoint[], places: Places, role: string, to: Triple, both: boolean, forward: Triple): Places {
  const next = { ...places }
  const put = (joint: CharacterPlacedJoint, by: Triple) => { if (size(by) < LEAST) delete next[joint.role]; else next[joint.role] = plus(joint.position, by) }
  const joint = joints.find(entry => entry.role === role)
  if (!joint) return places
  put(joint, plus(to, joint.position, -1))
  const twin = both ? joints.find(entry => entry.role === otherSide(role)) : undefined
  if (twin) {
    // The body's own left, so a character that faces another way is mirrored across itself.
    const length = Math.hypot(forward[0], forward[2]) || 1
    const left: Triple = [forward[2] / length, 0, -forward[0] / length]
    const by = plus(to, places[role] ?? joint.position, -1)
    const mirrored = plus(by, left, -2 * (by[0] * left[0] + by[2] * left[2]))
    put(twin, plus(plus(places[twin.role] ?? twin.position, mirrored), twin.position, -1))
  }
  return next
}

/** Joints back where the rig has them. */
export const without = (places: Places, ...roles: string[]): Places => Object.fromEntries(Object.entries(places).filter(([role]) => !roles.includes(role)))

/** One whole drag is one step back, however many places it passed through. */
export function changed(history: JointHistory, places: Places, settled: boolean): JointHistory {
  const before = history.before ?? history.places
  return settled ? { past: JSON.stringify(before) === JSON.stringify(places) ? history.past : [...history.past, before], places, future: [] } : { ...history, places, before }
}
export const undone = (history: JointHistory): JointHistory => history.past.length === 0 ? history
  : { past: history.past.slice(0, -1), places: history.past.at(-1)!, future: [history.places, ...history.future] }
export const redone = (history: JointHistory): JointHistory => history.future.length === 0 ? history
  : { past: [...history.past, history.places], places: history.future[0], future: history.future.slice(1) }

/** Where each node of the drawn skeleton belongs now, with the back and neck carried along. */
export function nodePlaces(joints: CharacterPlacedJoint[], places: Places): Map<number, Triple> {
  const found = new Map<number, Triple>()
  for (const joint of joints) {
    const to = places[joint.role]
    if (!to) continue
    found.set(joint.node, to)
    for (const { node, position, share } of joint.followers) found.set(node, plus(found.get(node) ?? position, plus(to, joint.position, -1), share))
  }
  return found
}

interface Hit { distance: number; entering: boolean }
/**
 * The middle of the limb along the line of sight, so a joint dragged from the
 * front does not end up on the skin. Nothing when the line does not cross
 * something as thick as a limb near where the joint is.
 */
export function middleOf(hits: Hit[], at: number, height: number): number | undefined {
  const solids: [number, number][] = []
  let depth = 0
  let start = 0
  let last: Hit | undefined
  for (const hit of [...hits].sort((a, b) => a.distance - b.distance)) {
    // An edge shared by two faces is met twice.
    if (last && last.entering === hit.entering && hit.distance - last.distance < 1e-5) continue
    last = hit
    if (hit.entering) { if (depth === 0) start = hit.distance; depth += 1 }
    else if (depth > 0) { depth -= 1; if (depth === 0) solids.push([start, hit.distance]) }
  }
  const off = ([from, to]: [number, number]) => at < from ? from - at : at > to ? at - to : 0
  const nearest = solids.sort((a, b) => off(a) - off(b))[0]
  if (!nearest) return undefined
  const [thick, middle] = [nearest[1] - nearest[0], (nearest[0] + nearest[1]) / 2]
  return thick > 0.025 * height && thick < 0.3 * height && Math.abs(middle - at) < 0.12 * height ? middle : undefined
}

/** Whether two sets of placements ask for the same rig. */
export const samePlaces = (a: Places, b: Places) => Object.keys(a).length === Object.keys(b).length && Object.entries(a).every(([role, to]) => b[role]?.every((value, axis) => value === to[axis]))

const draftKey = (assetId: string) => `framewright.animate.joints.${assetId}`
export function readJoints(assetId: string): Places | undefined {
  try {
    const kept = JSON.parse(localStorage.getItem(draftKey(assetId)) ?? 'null') as Places | null
    return kept && Object.keys(kept).length > 0 && Object.values(kept).every(place => Array.isArray(place) && place.length === 3 && place.every(Number.isFinite)) ? kept : undefined
  } catch { return undefined }
}
export function keepJoints(assetId: string, places: Places | undefined) {
  try {
    if (places && Object.keys(places).length > 0) localStorage.setItem(draftKey(assetId), JSON.stringify(places))
    else localStorage.removeItem(draftKey(assetId))
  } catch { /* A full or blocked store only loses the safety net, not the work on screen. */ }
}

/** The rig last asked for from this version's placed joints, so joints nobody made a rig from can be told from joints that have one. */
export interface AskedRig { jobId: string; places: Places }
const askedKey = (assetId: string) => `framewright.animate.joints.asked.${assetId}`
export function readAsked(assetId: string): AskedRig | undefined {
  try {
    const kept = JSON.parse(localStorage.getItem(askedKey(assetId)) ?? 'null') as AskedRig | null
    return typeof kept?.jobId === 'string' && kept.places && typeof kept.places === 'object' ? kept : undefined
  } catch { return undefined }
}
export function keepAsked(assetId: string, asked: AskedRig) {
  try { localStorage.setItem(askedKey(assetId), JSON.stringify(asked)) } catch { /* Only the reminder is lost, and it errs towards reminding. */ }
}
