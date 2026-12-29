import type { CharacterPart, CharacterListItem, CharacterMotionScript, CharacterNodeTrack, CharacterPose, MotionEase, Triple } from './types'

/** Motions are worked out thirty times a second, so a key sits on one of those moments. */
export const FRAME = 1 / 30
export const LONGEST = 30
export const onFrame = (time: number) => Number((Math.round(time / FRAME) * FRAME).toFixed(4))

/** The key at a moment, or -1. An assistant may put one between two frames, and either frame is that key. */
export const keyAt = (script: CharacterMotionScript, time: number) => script.keys.findIndex(key => Math.abs(key.time - time) < FRAME / 2 + 0.001)

/** The script with this pose at this moment: the key there changed, or a new one put in its place in time. */
export function withKey(script: CharacterMotionScript, time: number, pose: CharacterPose): CharacterMotionScript {
  // A length need not fall on a frame, and rounding up past it would leave a key outside the motion.
  time = Math.min(onFrame(Math.max(time, 0)), script.duration)
  const at = keyAt(script, time)
  if (at >= 0) return { ...script, keys: script.keys.map((key, index) => index === at ? { ...key, pose } : key) }
  const keys = [...script.keys, { time, pose }]
  return { ...script, keys: keys.sort((a, b) => a.time - b.time) }
}

/** The script without the key at this moment. The last key stays: a motion with none is nothing. */
export function withoutKey(script: CharacterMotionScript, time: number): CharacterMotionScript {
  const at = keyAt(script, time)
  return at < 0 || script.keys.length < 2 ? script : { ...script, keys: script.keys.filter((_, index) => index !== at) }
}

export function withEase(script: CharacterMotionScript, time: number, ease: MotionEase): CharacterMotionScript {
  const at = keyAt(script, time)
  return at < 0 ? script : { ...script, keys: script.keys.map((key, index) => index === at ? { ...key, ease } : key) }
}

/** A new length keeps every key's share of it, so a motion made longer is the same motion slower. */
export function withDuration(script: CharacterMotionScript, duration: number): CharacterMotionScript {
  const next = Math.min(LONGEST, Math.max(0.2, onFrame(duration)))
  const scale = script.duration > 0 ? next / script.duration : 1
  const keys = script.keys.map(key => ({ ...key, time: Math.min(next, onFrame(key.time * scale)) }))
  // Shortened far enough, two keys can land on one moment; the later one is where the motion was going.
  return { ...script, duration: next, keys: keys.filter((key, index) => index === keys.length - 1 || keys[index + 1].time - key.time > FRAME / 2) }
}

/** Where a foot is, left and forward. A foot's own first number is outward, so the right one is turned about. */
const footAt = (foot?: Triple | null, side = 1): [number, number] => [(foot?.[0] ?? 0) * side, foot?.[2] ?? 0]

/** The ground between the feet, left and forward: what the hips are over, however far a character has walked. */
export function betweenFeet(pose: CharacterPose): [number, number] {
  // A leg aimed by its thigh hangs from the hips, and says nothing about the ground.
  const feet = [pose.leftLeg, pose.rightLeg].flatMap((leg, index) => leg?.thigh || leg?.shin ? [] : [footAt(leg?.foot, index ? -1 : 1)])
  return feet.length ? [0, 1].map(axis => feet.reduce((sum, foot) => sum + foot[axis], 0) / feet.length) as [number, number] : [0, 0]
}

/**
 * Left and forward: how far the character has gone by the last key, in leg
 * lengths, or nothing when it stays about where it stands. The middle of the
 * three answers is taken, so one foot or the hips out of place cannot spoil it.
 */
function gone(script: CharacterMotionScript): [number, number] | undefined {
  const [first, last] = [script.keys[0].pose, script.keys.at(-1)!.pose]
  const from = (was?: Triple | null, is?: Triple | null, side = 1) => [0, 1].map(axis => footAt(is, side)[axis] - footAt(was, side)[axis])
  const parts = [from(first.hips, last.hips), from(first.leftLeg?.foot, last.leftLeg?.foot), from(first.rightLeg?.foot, last.rightLeg?.foot, -1)]
  const [x, z] = [0, 1].map(axis => parts.map(part => part[axis]).sort((a, b) => a - b)[1])
  return Math.hypot(x, z) >= 1 ? [x, z] : undefined
}

/** Ends as it starts, which is what makes a loop close. One that walks ends that much further on. */
export function closed(script: CharacterMotionScript): CharacterMotionScript {
  const { pose } = script.keys[0]
  const far = gone(script)
  if (!far) return { ...withKey(script, script.duration, pose), loop: true }
  const on = (place?: Triple | null, side = 1): Triple => [(place?.[0] ?? 0) + far[0] * side, place?.[1] ?? 0, (place?.[2] ?? 0) + far[1]]
  return { ...withKey(script, script.duration, {
    ...pose, hips: on(pose.hips), leftLeg: { ...pose.leftLeg, foot: on(pose.leftLeg?.foot) }, rightLeg: { ...pose.rightLeg, foot: on(pose.rightLeg?.foot, -1) },
  }), loop: true }
}

/** Where on the ground a motion that goes somewhere has got to, x and z in the scene, between the frames either side. */
export function journeyAt(journey: number[][] | null | undefined, framesPerSecond: number, time: number): [number, number] {
  if (!journey?.length) return [0, 0]
  const at = Math.min(Math.max(time * framesPerSecond, 0), journey.length - 1)
  const [before, after] = [journey[Math.floor(at)], journey[Math.ceil(at)]]
  return [0, 1].map(axis => before[axis] + (after[axis] - before[axis]) * (at % 1)) as [number, number]
}

/** The same pose seen in a mirror. A limb's numbers already mean "outwards", so its side is all that changes. */
export function mirrored(pose: CharacterPose): CharacterPose {
  const turned = (value?: Triple | null): Triple | null | undefined => value && [value[0], -value[1], -value[2]]
  return {
    ...pose, hips: pose.hips && [-pose.hips[0], pose.hips[1], pose.hips[2]],
    hipsTurn: turned(pose.hipsTurn), spine: turned(pose.spine), head: turned(pose.head),
    leftArm: pose.rightArm, rightArm: pose.leftArm, leftLeg: pose.rightLeg, rightLeg: pose.leftLeg,
  }
}

export interface Placed { rotation: [number, number, number, number]; translation?: Triple; scale?: Triple }

/** One node of a worked-out motion at a moment, part way between the frames either side of it. */
export function sampleTrack(track: CharacterNodeTrack, frameCount: number, framesPerSecond: number, time: number): Placed {
  const at = Math.min(Math.max(time * framesPerSecond, 0), frameCount - 1)
  const before = Math.floor(at)
  const after = Math.min(before + 1, frameCount - 1)
  const part = at - before
  const mix = (values: number[], width: number) => Array.from({ length: width }, (_, k) => values[before * width + k] * (1 - part) + values[after * width + k] * part)
  // Neighbouring frames are a thirtieth of a second apart, close enough that a straight blend, made whole again, is the turn between them.
  const turn = mix(track.rotations, 4)
  const size = Math.hypot(...turn) || 1
  return {
    rotation: turn.map(value => value / size) as Placed['rotation'],
    translation: track.translations ? mix(track.translations, 3) as Triple : undefined,
    scale: track.scales ? mix(track.scales, 3) as Triple : undefined,
  }
}

export interface CharacterFamily { id: string; name: string; versions: CharacterListItem[]; working: CharacterListItem; rigged?: CharacterListItem }

/** One entry for each character rather than each file: its versions newest first, and the newest that has a skeleton. */
export function families(items: CharacterListItem[]): CharacterFamily[] {
  const groups = new Map<string, CharacterListItem[]>()
  for (const item of items) groups.set(item.familyId, [...groups.get(item.familyId) ?? [], item])
  return [...groups].map(([id, members]) => {
    const versions = members.sort((a, b) => b.revisionNumber - a.revisionNumber)
    const working = versions.find(item => item.isCurrentRevision) ?? versions[0]
    return { id, name: working.name, versions, working, rigged: working.hasSkeleton ? working : versions.find(item => item.hasSkeleton) }
  }).sort((a, b) => Number(Boolean(b.rigged)) - Number(Boolean(a.rigged)) || a.name.localeCompare(b.name))
}

export const PART_WORDS: Record<CharacterPart, string> = { hips: 'Hips', leftHand: 'Left hand', rightHand: 'Right hand', leftFoot: 'Left foot', rightFoot: 'Right foot' }

export const seconds = (value: number) => `${value.toFixed(2)} s`

/** Unsaved work, kept in this browser so leaving the page does not lose it. */
export interface MotionDraft { script: CharacterMotionScript; replaces?: string }
const draftKey = (assetId: string) => `framewright.animate.draft.${assetId}`
export function readDraft(assetId: string): MotionDraft | undefined {
  try {
    const draft = JSON.parse(localStorage.getItem(draftKey(assetId)) ?? 'null') as MotionDraft | null
    return Array.isArray(draft?.script?.keys) && draft.script.keys.length > 0 ? draft : undefined
  } catch { return undefined }
}
export function keepDraft(assetId: string, draft: MotionDraft | undefined) {
  try {
    if (draft) localStorage.setItem(draftKey(assetId), JSON.stringify(draft))
    else localStorage.removeItem(draftKey(assetId))
  } catch { /* A full or blocked store only loses the safety net, not the work on screen. */ }
}
