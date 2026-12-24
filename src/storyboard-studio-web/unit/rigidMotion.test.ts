import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { Object3D, Vector3 } from 'three'
import { rigidMotionAt } from '../src/rigidMotion.ts'
import type { SceneRigidMotionSummary } from '../src/types.ts'

/**
 * A rigid part's pivot and axis are the object's own. However the object is
 * placed, turned, or scaled, its own hinge stays exactly where it was and the
 * rest swings about its own axis. RigidMotionPivotTests.cs holds the service
 * to the same shared cases, so the screen and the service give the same numbers.
 */
type Case = {
  name: string; position: number[]; rotation: number[]; scale: number[]
  motion: SceneRigidMotionSummary; time: number
  expected: { position: number[]; rotation: number[]; angle: number }
}
type LegacyCase = Omit<Case, 'time' | 'expected'> & { ownHinge: number[] | null; samples: (Case['expected'] & { time: number })[] }
const legacyCases = (JSON.parse(readFileSync(fileURLToPath(new URL('../../../fixtures/rigid-motion/legacy-cases.json', import.meta.url)), 'utf8')) as { cases: LegacyCase[] }).cases
const cases = (JSON.parse(readFileSync(fileURLToPath(new URL('../../../fixtures/rigid-motion/cases.json', import.meta.url)), 'utf8')) as { cases: Case[] }).cases

/** An object's own point in the scene, drawn exactly the way the viewport draws a placed object. */
const drawn = (local: readonly number[], position: readonly number[], rotation: readonly number[], scale: readonly number[]) => {
  const object = new Object3D()
  object.position.set(position[0], position[1], position[2])
  object.rotation.set(rotation[0], rotation[1], rotation[2])
  object.scale.set(scale[0], scale[1], scale[2])
  object.updateMatrixWorld(true)
  return object.localToWorld(new Vector3(local[0], local[1], local[2]))
}

const near = (actual: Vector3, expected: Vector3, because: string) =>
  assert.ok(actual.distanceTo(expected) < 1e-9, `${because}: expected ${expected.toArray().map(v => v.toFixed(4))}, got ${actual.toArray().map(v => v.toFixed(4))}`)

const round = (value: number) => Math.round(value * 1e4) / 1e4 + 0

test('a pivot on a turned object stays at the object\'s own point', () => {
  // Turned a quarter about Y, hinged one metre along its own X.
  const motion: SceneRigidMotionSummary = { pivot: [1, 0, 0], axis: 'Y', fromRadians: 0, toRadians: Math.PI / 2, seconds: 2, pingPong: false, motionVersion: 2 }
  for (const playhead of [0, 0.5, 1, 2]) {
    const swung = rigidMotionAt(motion, [0, 0, 0], [0, Math.PI / 2, 0], [1, 1, 1], playhead)
    near(drawn(motion.pivot, swung.position, swung.rotation, [1, 1, 1]), new Vector3(0, 0, -1), `hinge at ${playhead} s`)
  }
})

test('the viewport gives the shared cases\' numbers', () => {
  assert.ok(cases.length > 0)
  for (const item of cases) {
    const swung = rigidMotionAt(item.motion, item.position, item.rotation, item.scale, item.time)
    assert.deepEqual(swung.position.map(round), item.expected.position, `${item.name}: position`)
    assert.deepEqual(swung.rotation.map(round), item.expected.rotation, `${item.name}: rotation`)
    assert.equal(round(swung.angle), item.expected.angle, `${item.name}: angle`)
  }
})

test('every shared case is drawn as its resting self turned about its own hinge line', () => {
  // Checked against three.js's own object transform, not this module's
  // arithmetic: at every playhead the drawn object is its resting self turned
  // by the swing angle about the line through its own hinge along its own axis.
  for (const item of cases) {
    const hinge = drawn(item.motion.pivot, item.position, item.rotation, item.scale)
    const along = [...item.motion.pivot]
    along[['X', 'Y', 'Z'].indexOf(item.motion.axis)] += 1
    const direction = drawn(along, item.position, item.rotation, item.scale).sub(hinge).normalize()
    for (let step = 0; step <= 4; step++) {
      const playhead = item.motion.seconds * step / 4
      const swung = rigidMotionAt(item.motion, item.position, item.rotation, item.scale, playhead)
      for (const corner of [[0, 0, 0], [0.5, -0.5, 0.5], [-0.5, 0.5, -0.5], [1, 1, 0], [0, -1, 1]]) {
        const rest = drawn(corner, item.position, item.rotation, item.scale)
        const expected = rest.clone().sub(hinge).applyAxisAngle(direction, swung.angle).add(hinge)
        near(drawn(corner, swung.position, swung.rotation, item.scale), expected, `${item.name} at ${playhead} s`)
      }
    }
  }
})

test('a swing saved before its hinge was its own is drawn as it always was, and so is its carried-over hinge', () => {
  const same = (actual: number[], expected: number[], because: string) => actual.forEach((value, axis) =>
    assert.ok(Math.abs(value - expected[axis]) < 0.00015, `${because}: expected ${expected}, got ${actual}`))
  assert.ok(legacyCases.some(item => item.ownHinge) && legacyCases.some(item => !item.ownHinge))
  for (const item of legacyCases) {
    // Recorded before a motion named its rules, as a finished still still has it.
    assert.equal(item.motion.motionVersion, undefined)
    for (const sample of item.samples) {
      const drawnNow = rigidMotionAt(item.motion, item.position, item.rotation, item.scale, sample.time)
      same(drawnNow.position, sample.position, `${item.name} at ${sample.time} s`)
      same(drawnNow.rotation, sample.rotation, `${item.name} turned at ${sample.time} s`)
      assert.deepEqual(rigidMotionAt({ ...item.motion, motionVersion: 1 }, item.position, item.rotation, item.scale, sample.time), drawnNow)
      if (!item.ownHinge) continue
      const carried = rigidMotionAt({ ...item.motion, pivot: item.ownHinge, motionVersion: 2 }, item.position, item.rotation, item.scale, sample.time)
      same(carried.position, sample.position, `${item.name}, carried over, at ${sample.time} s`)
      same(carried.rotation, sample.rotation, `${item.name}, carried over, turned at ${sample.time} s`)
    }
  }
})

test('a playhead past the end holds the end pose', () => {
  const item = cases[1]
  assert.deepEqual(rigidMotionAt(item.motion, item.position, item.rotation, item.scale, item.motion.seconds + 5),
    rigidMotionAt(item.motion, item.position, item.rotation, item.scale, item.motion.seconds))
})
