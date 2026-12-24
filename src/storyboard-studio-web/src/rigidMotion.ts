import type { SceneRigidMotionSummary } from './types'

/**
 * The rules a swing plays under, as RigidMotionSampler.cs has them:
 * - 1, saved before the hinge was the object's own: the pivot is an offset
 *   along the scene's axes, and the angle is added to one saved turn. A motion
 *   that names no version is one of these.
 * - 2, the object's own hinge. Every new swing gets it.
 */
export const legacyRigidMotionVersion = 1
export const currentRigidMotionVersion = 2

/**
 * Where a rigid part is drawn at one playhead, given where the artist placed
 * it. The pivot and the axis are the object's own: the pivot is a point in its
 * local space, before its scale, and the axis is one of its own X, Y, or Z. So
 * a door hinged at its own edge stays hinged there however it was placed,
 * turned, or scaled, and that edge is the one point the swing leaves where it is.
 *
 * This is the same arithmetic, step for step, as RigidMotionSampler.cs, so what
 * the artist sees at a given playhead is what the service says is true then.
 * fixtures/rigid-motion/cases.json holds both sides to the same numbers.
 */
export function rigidMotionAt(motion: SceneRigidMotionSummary, position: readonly number[], rotation: readonly number[], scale: readonly number[], playhead: number) {
  const ratio = motion.seconds > 0 ? Math.min(Math.max(playhead, 0), motion.seconds) / motion.seconds : 0
  // Ping-pong runs out and back inside the same duration.
  const eased = motion.pingPong ? (ratio <= 0.5 ? ratio * 2 : (1 - ratio) * 2) : ratio
  const angle = motion.fromRadians + (motion.toRadians - motion.fromRadians) * eased
  const index = motion.axis === 'X' ? 0 : motion.axis === 'Y' ? 1 : 2
  const naive = [rotation[0], rotation[1], rotation[2]]
  naive[index] += angle

  if ((motion.motionVersion ?? legacyRigidMotionVersion) < currentRigidMotionVersion) {
    const swung = apply(axisTurn(index, angle), motion.pivot)
    return { angle, position: position.map((value, axis) => value + motion.pivot[axis] - swung[axis]), rotation: naive }
  }

  const placed = eulerMatrix(rotation)
  const swing = axisTurn(index, angle)
  // The hinge as the object holds it: scaled, not yet turned.
  const hinge = [motion.pivot[0] * scale[0], motion.pivot[1] * scale[1], motion.pivot[2] * scale[2]]
  // Turning about the hinge is a turn about the object's origin plus the
  // offset that puts the hinge back where it was, carried into the scene by
  // the object's own turn.
  const swungHinge = apply(swing, hinge)
  const offset = apply(placed, [hinge[0] - swungHinge[0], hinge[1] - swungHinge[1], hinge[2] - swungHinge[2]])

  return {
    angle,
    position: [position[0] + offset[0], position[1] + offset[1], position[2] + offset[2]],
    rotation: nearestEuler(multiply(placed, swing), naive),
  }
}

/** Row-major 3×3. */
type Matrix = number[]

/** three.js's default XYZ Euler order: the matrix Rx·Ry·Rz. */
function eulerMatrix(rotation: readonly number[]): Matrix {
  const a = Math.cos(rotation[0]), b = Math.sin(rotation[0])
  const c = Math.cos(rotation[1]), d = Math.sin(rotation[1])
  const e = Math.cos(rotation[2]), f = Math.sin(rotation[2])
  const ae = a * e, af = a * f, be = b * e, bf = b * f
  return [
    c * e, -c * f, d,
    af + be * d, ae - bf * d, -b * c,
    bf - ae * d, be + af * d, a * c,
  ]
}

function axisTurn(index: number, angle: number): Matrix {
  const c = Math.cos(angle), s = Math.sin(angle)
  if (index === 0) return [1, 0, 0, 0, c, -s, 0, s, c]
  if (index === 1) return [c, 0, s, 0, 1, 0, -s, 0, c]
  return [c, -s, 0, s, c, 0, 0, 0, 1]
}

function multiply(m: Matrix, n: Matrix): Matrix {
  const out: number[] = []
  for (let row = 0; row < 3; row++)
    for (let column = 0; column < 3; column++)
      out.push(m[row * 3] * n[column] + m[row * 3 + 1] * n[3 + column] + m[row * 3 + 2] * n[6 + column])
  return out
}

function apply(m: Matrix, v: readonly number[]) {
  return [
    m[0] * v[0] + m[1] * v[1] + m[2] * v[2],
    m[3] * v[0] + m[4] * v[1] + m[5] * v[2],
    m[6] * v[0] + m[7] * v[1] + m[8] * v[2],
  ]
}

/**
 * The XYZ Euler turns of a rotation, written as close as they can be to the
 * saved turns plus the swing. Every rotation has two such readings (and a
 * whole family at ±90° about Y); picking the one nearest the obvious answer
 * keeps a door turned about its own Y reading as one number going up, not
 * as a half turn about the other two axes.
 */
function nearestEuler(m: Matrix, naive: readonly number[]) {
  const y = Math.asin(Math.min(1, Math.max(-1, m[2])))
  const [x, z] = Math.abs(m[2]) < 0.999999999999
    ? [Math.atan2(-m[5], m[8]), Math.atan2(-m[1], m[0])]
    : [Math.atan2(m[7], m[4]), 0]
  const readings = [[x, y, z], [x + Math.PI, Math.PI - y, z + Math.PI]]
    .map(reading => reading.map((value, axis) => value + 2 * Math.PI * Math.floor((naive[axis] - value) / (2 * Math.PI) + 0.5)))
  const distance = (reading: number[]) => reading.reduce((sum, value, axis) => sum + Math.abs(value - naive[axis]), 0)
  return distance(readings[1]) < distance(readings[0]) ? readings[1] : readings[0]
}
