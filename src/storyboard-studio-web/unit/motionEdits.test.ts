import { test } from 'node:test'
import assert from 'node:assert/strict'
import { MotionEdits } from '../src/motionEdits.ts'
import type { MotionDraft } from '../src/characterMotion.ts'
import type { CharacterMotionScript, CharacterPose, CharacterPoseResult } from '../src/types.ts'

const script: CharacterMotionScript = { name: 'Bow', duration: 2, loop: false, keys: [{ time: 0, pose: {} }, { time: 2, pose: {} }] }
const quiet = async () => { for (let at = 0; at < 20; at++) await Promise.resolve() }

/** The service, answering only when told to. A drag sets the hand to where it was dragged. */
function bench(rest = 10_000) {
  const asked: (() => void)[] = []
  const drafts: (MotionDraft | undefined)[] = []
  const errors: unknown[] = []
  const result = (pose: CharacterPose): CharacterPoseResult => ({ pose, tracks: [], handles: [], notes: [] })
  const edits = new MotionEdits({
    solve: (pose, drag) => new Promise(done => asked.push(() => done(result(drag ? { ...pose, leftArm: { hand: drag.to } } : pose)))),
    read: (from, time) => Promise.resolve(result(from.keys.find(key => Math.abs(key.time - time) < 0.02)?.pose ?? {})),
    changed: () => undefined, failed: reason => errors.push(reason), keep: draft => drafts.push(draft), rest,
  })
  const answer = async () => { await quiet(); asked.shift()?.(); await quiet() }
  return { edits, asked, answer, drafts, errors, keys: () => edits.edit!.script.keys.map(key => [key.time, key.pose.leftArm?.hand?.[0], key.pose.spine?.[0]]) }
}
const drag = (x: number) => ['leftHand', [x, 0, 0]] as const

test('a drag not yet answered when the time is moved lands on the moment it was made at', async () => {
  const { edits, answer, keys } = bench()
  edits.open(script); edits.moveTo(1); await quiet()
  edits.drag(...drag(5) as ['leftHand', [number, number, number]])
  edits.moveTo(1.5)
  await answer()
  assert.deepEqual(keys(), [[0, undefined, undefined], [1, 5, undefined], [2, undefined, undefined]])
})

test('a save waits for the last drag, and holds it', async () => {
  const { edits, answer } = bench()
  edits.open(script); await quiet()
  edits.drag('leftHand', [1, 0, 0]); await quiet()
  edits.drag('leftHand', [2, 0, 0]); edits.drag('leftHand', [3, 0, 0])
  let sent: CharacterMotionScript | undefined
  const saving = edits.save(async kept => { sent = kept; return { id: 'a' } }, false)
  await quiet()
  assert.equal(sent, undefined)
  // Three moves are two questions: the one already away, and the newest.
  await answer(); await answer()
  await saving
  assert.equal(sent!.keys[0].pose.leftArm?.hand?.[0], 3)
  assert.deepEqual([edits.edit!.saved, edits.edit!.replaces], [true, 'a'])
})

test('two sliders and a drag in one breath all count', async () => {
  const { edits, answer, keys } = bench()
  edits.open(script); await quiet()
  edits.drag('leftHand', [4, 0, 0]); await quiet()
  edits.turn(pose => ({ ...pose, spine: [30, 0, 0] }))
  edits.turn(pose => ({ ...pose, head: [10, 0, 0] }))
  assert.deepEqual(edits.pose.spine, [30, 0, 0])
  await answer(); await answer()
  await edits.settle()
  assert.deepEqual(keys()[0], [0, 4, 30])
  assert.deepEqual(edits.edit!.script.keys[0].pose.head, [10, 0, 0])
})

test('undo keeps the name, and a time past the shorter motion comes back inside it', async () => {
  const { edits, answer, keys } = bench()
  edits.open({ ...script, name: '' }); await quiet()
  await edits.reshape(from => ({ ...from, duration: 4, keys: [{ time: 0, pose: {} }, { time: 4, pose: {} }] }))
  edits.rename('Wave')
  edits.moveTo(4); await quiet()
  await edits.undo(); await quiet()
  assert.deepEqual([edits.edit!.script.name, edits.edit!.script.duration, edits.time], ['Wave', 2, 2])
  edits.drag('leftHand', [7, 0, 0]); await answer(); await edits.settle()
  assert.deepEqual(keys(), [[0, undefined, undefined], [2, 7, undefined]])
  await edits.undo(); await edits.redo()
  assert.equal(keys()[1][1], 7)
  assert.equal(edits.edit!.script.name, 'Wave')
})

test('a save answered after another motion was opened does not claim it', async () => {
  const { edits } = bench()
  edits.open(script); await quiet()
  let done = (_: { id: string }) => {}
  const saving = edits.save(() => new Promise(answer => { done = answer }), false)
  await quiet()
  edits.discard()
  edits.open({ ...script, name: 'Other' }, { replaces: 'other' })
  done({ id: 'mine' })
  await saving
  assert.deepEqual([edits.edit!.replaces, edits.edit!.saved], ['other', false])
})

test('leaving mid-drag still keeps that drag in the draft, and discarding keeps nothing', async () => {
  const { edits, answer, drafts } = bench()
  edits.open(script); await quiet()
  edits.drag('leftHand', [9, 0, 0])
  void edits.settle()
  await answer()
  assert.equal(drafts.at(-1)!.script.keys[0].pose.leftArm?.hand?.[0], 9)
  edits.drag('leftHand', [10, 0, 0])
  edits.discard()
  await answer()
  assert.equal(drafts.at(-1), undefined)
  assert.equal(edits.edit, undefined)
})

test('a brought-back draft counts as work that would be lost', async () => {
  const { edits } = bench()
  edits.open(script, { restored: true })
  assert.equal(edits.unsaved, true)
  edits.open(script, { saved: true })
  assert.equal(edits.unsaved, false)
  edits.rename('Deep bow')
  assert.equal(edits.unsaved, true)
})

test('a pose the service refuses is dropped and said, not saved', async () => {
  const errors: unknown[] = []
  const edits = new MotionEdits({
    solve: () => Promise.reject(new Error('no')), read: () => Promise.resolve({ pose: {}, tracks: [], handles: [], notes: [] }),
    changed: () => undefined, failed: reason => errors.push(reason), keep: () => undefined, rest: 0,
  })
  edits.open(script); await quiet()
  edits.turn(pose => ({ ...pose, spine: [999, 0, 0] })); await quiet()
  await edits.settle()
  assert.equal(errors.length, 1)
  assert.equal(edits.edit!.script.keys[0].pose.spine, undefined)
})
