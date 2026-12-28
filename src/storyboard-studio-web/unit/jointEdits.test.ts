import assert from 'node:assert/strict'
import { test } from 'node:test'
import { changed, middleOf, movedBy, nodePlaces, NOTHING_MOVED, placed, redone, samePlaces, undone, without } from '../src/jointEdits.ts'
import type { CharacterPlacedJoint, Triple } from '../src/types.ts'

const joint = (role: string, node: number, position: Triple, followers: CharacterPlacedJoint['followers'] = []): CharacterPlacedJoint => ({ role, words: role, node, position, followers })
const joints = [
  joint('hips', 1, [0, 1, 0], [{ node: 2, position: [0, 1.1, 0], share: 0.75 }]), joint('chest', 3, [0, 1.4, 0], [{ node: 2, position: [0, 1.1, 0], share: 0.25 }]),
  joint('leftLowerLeg', 4, [0.1, 0.4, 0]), joint('rightLowerLeg', 5, [-0.12, 0.45, 0.01])]
const near = (actual: Triple | undefined, expected: Triple) => actual!.forEach((value, index) => assert.ok(Math.abs(value - expected[index]) < 1e-9, `${actual} is not ${expected}`))

test('the other side moves the same way, from where it is, across the way the body faces', () => {
  const facing = placed(joints, {}, 'leftLowerLeg', [0.15, 0.5, 0.02], true, [0, 0, 1])
  near(facing.rightLowerLeg, [-0.17, 0.55, 0.03])
  // Facing along X, the body's left is -Z.
  const turned = placed(joints, {}, 'leftLowerLeg', [0.13, 0.4, 0.05], true, [1, 0, 0])
  near(turned.rightLowerLeg, [-0.09, 0.45, -0.04])
  assert.deepEqual(Object.keys(placed(joints, {}, 'leftLowerLeg', [0.15, 0.5, 0], false, [0, 0, 1])), ['leftLowerLeg'])
  assert.deepEqual(Object.keys(placed(joints, {}, 'hips', [0, 1.05, 0], true, [0, 0, 1])), ['hips'])
})

test('a joint corrected on its own side keeps that correction when both sides move after it', () => {
  const own = placed(joints, {}, 'rightLowerLeg', [-0.12, 0.53, 0.01], false, [0, 0, 1])
  const both = placed(joints, own, 'leftLowerLeg', [0.1, 0.41, 0], true, [0, 0, 1])
  near(both.rightLowerLeg, [-0.12, 0.54, 0.01])
  near(both.leftLowerLeg, [0.1, 0.41, 0])
  assert.deepEqual(Object.keys(without(both, 'leftLowerLeg')), ['rightLowerLeg'])
})

test('a joint put back where it was is not a moved joint', () => {
  const places = placed(joints, {}, 'leftLowerLeg', [0.1, 0.5, 0], true, [0, 0, 1])
  assert.ok(Math.abs(movedBy(joints[2], places) - 0.1) < 1e-9)
  assert.deepEqual(placed(joints, places, 'leftLowerLeg', [0.1, 0.4002, 0], true, [0, 0, 1]), {})
})

test('one drag is one step back, and a new change ends the way forward', () => {
  const at = (y: number) => ({ leftLowerLeg: [0.1, y, 0] as Triple })
  let history = [0.41, 0.45, 0.5].reduce((so, y, index) => changed(so, at(y), index === 2), NOTHING_MOVED)
  assert.equal(history.past.length, 1)
  history = changed(history, at(0.6), true)
  history = undone(history)
  assert.deepEqual(history.places, at(0.5))
  assert.deepEqual(redone(history).places, at(0.6))
  assert.deepEqual(undone(undone(history)).places, {})
  assert.equal(changed(history, at(0.7), true).future.length, 0)
  // A press that moved nothing is not a step.
  assert.equal(changed(history, history.places, true).past.length, history.past.length)
})

test('the back is carried between the hips and the chest, by its share of each', () => {
  const places = nodePlaces(joints, { hips: [0, 1.2, 0], chest: [0.4, 1.4, 0] })
  near(places.get(2), [0.1, 1.25, 0])
  near(places.get(1), [0, 1.2, 0])
  assert.equal(places.has(4), false)
})

test('the middle is found inside the limb the joint is in, and nowhere when there is no limb', () => {
  const through = (...pairs: [number, number][]) => pairs.flatMap(([from, to]) => [{ distance: from, entering: true }, { distance: to, entering: false }])
  // Two legs in line, seen from the side: the joint stays in its own.
  assert.equal(middleOf(through([2, 2.1], [2.2, 2.3]), 2.24, 1), 2.25)
  // Trousers and boot overlap: one limb from the first surface to the last.
  assert.equal(middleOf(through([2, 2.1], [2.04, 2.2]), 2.02, 1), 2.1)
  assert.equal(middleOf([{ distance: 2, entering: true }, { distance: 2.000001, entering: true }, { distance: 2.1, entering: false }], 2, 1), 2.05)
  assert.equal(middleOf([], 2, 1), undefined)
  // A sheet of cloth is not a limb, a whole wide body is not one either, and one far away is somebody else's.
  assert.equal(middleOf(through([2, 2.01]), 2, 1), undefined)
  assert.equal(middleOf(through([2, 2.4]), 2.2, 1), undefined)
  assert.equal(middleOf(through([2, 2.1]), 2.6, 1), undefined)
})

test('two sets of placements are the same only joint for joint and place for place', () => {
  const knee: Triple = [0.1, 0.5, 0]
  assert.ok(samePlaces({ a: knee, b: [0, 0, 0] }, { b: [0, 0, 0], a: [0.1, 0.5, 0] }))
  assert.ok(!samePlaces({ a: knee }, { a: [0.1, 0.51, 0] }))
  assert.ok(!samePlaces({ a: knee }, { a: knee, b: knee }))
  assert.ok(!samePlaces({ a: knee, b: knee }, { a: knee, c: knee }))
})
