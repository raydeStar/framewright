/**
 * Where a clip puts a scene object at one scene time.
 *
 * This is the service's SceneMotion.cs, line for line, and both are held to
 * the same hand-worked numbers in fixtures/motion/scene-motion.golden.json. The
 * viewport runs it locally every frame, so playing a scene never needs the
 * network, and what it draws is what the service says is true.
 *
 * A clip binding plays under the version of these rules it was saved with:
 * - 1, every binding saved before scene motion: the clip's root translation
 *   stays inside the pose exactly as the clip keys it, and the object stays
 *   where it was saved, whether the binding says Hold or Offset. That is how
 *   those stills and takes were drawn.
 * - 2, scene motion: the root's ground travel is measured from the trim-in and
 *   taken out of the pose; its height stays. In place (Hold) drops the travel;
 *   advancing (Offset) moves the object by it, turned and scaled by the object
 *   once, and a moving loop adds one cycle's travel per cycle.
 *
 * The clock is shared: a loop's exact seam starts the next cycle, and a clip
 * that does not loop answers its last instant, then holds its end in the
 * scene ('scene') or is refused ('strict', the raw API's range error).
 */

export const legacyMotionVersion = 1
export const currentMotionVersion = 2
export const sharedTravelVersion = 3

/** RAC video clips carry the actor transform on every top-level joint.
 * The compiler profile establishes that contract, including the root order.
 * Any other clip whose topmost bones are seen to cross the ground together is read the same way. */
export function clipDefaults(profileId: string | undefined, name: string, sharedTravel = false) {
  if (profileId === 'coat_hero_video') {
    return { motionVersion: sharedTravelVersion, rootMotion: name.endsWith('_baked') ? 'Offset' : 'Hold' } as const
  }
  return { motionVersion: sharedTravel ? sharedTravelVersion : currentMotionVersion, rootMotion: 'Hold' } as const
}

/** Sample from keys each time. Three may skip writing unchanged tracks on repeated seeks. */
export function sharedPosition(track: TranslationTrack | undefined, rest: Vec3, time: number, delta: Vec3): Vec3 {
  const position = track ? valueAt(track, time) : rest
  return [position[0] - delta[0], position[1], position[2] - delta[2]]
}

export type Vec3 = [number, number, number]
export type MotionMode = 'strict' | 'scene'
export type MotionPhase = 'Playing' | 'Looping' | 'Holding'

export interface ClipTiming { start: number; end: number; speed: number; loop: boolean }
export interface MotionClock { clipTime: number; cycle: number; phase: MotionPhase }
export type ClockResult = { ok: true; clock: MotionClock } | { ok: false; error: string }

/** A root translation track as glTF stores it: key times, and x, y, z per key in one flat run. */
export interface TranslationTrack { interpolation: 'LINEAR' | 'STEP'; times: ArrayLike<number>; values: ArrayLike<number> }

export function clockAt(timing: ClipTiming, time: number, mode: MotionMode): ClockResult {
  if (!Number.isFinite(time) || time < 0) return { ok: false, error: 'A sample time must be zero or more.' }
  const span = timing.end - timing.start
  if (!Number.isFinite(span) || span <= 0) return { ok: false, error: 'A clip trim must end after it starts.' }
  const rate = Number.isFinite(timing.speed) && timing.speed > 0 ? timing.speed : 1
  const elapsed = time * rate
  if (timing.loop) {
    // The truncating remainder, as C#'s % gives it; the cycle is rounded from
    // it so both languages agree on which side of a seam a time falls.
    const within = elapsed % span
    const cycle = Math.round((elapsed - within) / span)
    return { ok: true, clock: { clipTime: timing.start + within, cycle, phase: cycle === 0 ? 'Playing' : 'Looping' } }
  }
  if (elapsed <= span) return { ok: true, clock: { clipTime: timing.start + elapsed, cycle: 0, phase: 'Playing' } }
  if (mode === 'strict')
    return { ok: false, error: `This object's clip runs for ${Math.round(span / rate * 10000) / 10000} seconds at its own speed.` }
  return { ok: true, clock: { clipTime: timing.end, cycle: 0, phase: 'Holding' } }
}

/**
 * A translation at one time, as glTF specifies: the first key before the
 * first, the last after the last, and between them the last key at or before
 * the time, so a STEP key holds from its own time.
 */
export function valueAt(track: TranslationTrack, time: number): Vec3 {
  const { times, values } = track
  const at = (key: number): Vec3 => [values[key * 3], values[key * 3 + 1], values[key * 3 + 2]]
  if (times.length === 0) throw new Error('A track with no keys has no value.')
  if (time <= times[0]) return at(0)
  if (time >= times[times.length - 1]) return at(times.length - 1)
  let next = 1
  while (next < times.length && times[next] <= time) next++
  const previous = next - 1
  if (track.interpolation === 'STEP') return at(previous)
  const span = times[next] - times[previous]
  const ratio = span <= 0 ? 0 : (time - times[previous]) / span
  const from = at(previous)
  const to = at(next)
  return [0, 1, 2].map(part => from[part] + (to[part] - from[part]) * ratio) as Vec3
}

/**
 * The root bone's translation inside the pose, and the offset the object takes
 * on, both in the skeleton's own space before the object turns or scales them.
 */
export function rootAt(
  track: TranslationTrack | undefined, rest: Vec3, timing: ClipTiming, clock: MotionClock,
  motionVersion: number, advancing: boolean,
): { pose: Vec3; offset: Vec3 } {
  const at = (time: number): Vec3 => track && track.times.length > 0 ? valueAt(track, time) : [rest[0], rest[1], rest[2]]
  const now = at(clock.clipTime)
  if (motionVersion < currentMotionVersion) return { pose: [now[0], now[1], now[2]], offset: [0, 0, 0] }

  // The pelvis keeps its height and its rest ground position; its ground
  // travel never stays in the pose.
  const pose: Vec3 = [rest[0], now[1], rest[2]]
  if (!advancing) return { pose, offset: [0, 0, 0] }

  const origin = at(timing.start)
  const finish = at(timing.end)
  const cycleX = finish[0] - origin[0]
  const cycleZ = finish[2] - origin[2]
  return {
    pose,
    offset: [clock.cycle * cycleX + (now[0] - origin[0]), 0, clock.cycle * cycleZ + (now[2] - origin[2])],
  }
}

/**
 * A point in an object's own space placed in the scene: scaled, turned by
 * three.js's default XYZ Euler order (the matrix Rx·Ry·Rz), then moved. The
 * same expansion as the service's SceneFraming.Rotate.
 */
export function place(position: ArrayLike<number>, rotation: ArrayLike<number>, scale: ArrayLike<number>, local: ArrayLike<number>): Vec3 {
  const x = local[0] * scale[0], y = local[1] * scale[1], z = local[2] * scale[2]
  const a = Math.cos(rotation[0]), b = Math.sin(rotation[0])
  const c = Math.cos(rotation[1]), d = Math.sin(rotation[1])
  const e = Math.cos(rotation[2]), f = Math.sin(rotation[2])
  const ae = a * e, af = a * f, be = b * e, bf = b * f
  return [
    c * e * x - c * f * y + d * z + position[0],
    (af + be * d) * x + (ae - bf * d) * y - b * c * z + position[1],
    (bf - ae * d) * x + (be + af * d) * y + a * c * z + position[2],
  ]
}
