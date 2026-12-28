import { test } from 'node:test'
import assert from 'node:assert/strict'
import { closed, families, keyAt, mirrored, sampleTrack, withDuration, withEase, withKey, withoutKey } from '../src/characterMotion.ts'
import { formatWorkspaceRoute, parseRoute, addressChange } from '../src/routes.ts'
import type { CharacterListItem, CharacterMotionScript } from '../src/types.ts'

const script: CharacterMotionScript = { name: 'Bow', duration: 2, loop: false, keys: [{ time: 0, pose: {} }, { time: 1, pose: { spine: [30, 0, 0] }, ease: 'out' }, { time: 2, pose: {} }] }

test('a pose set on a key changes that key, and anywhere else becomes a key in its place', () => {
  const changed = withKey(script, 1.01, { spine: [40, 0, 0] })
  assert.equal(changed.keys.length, 3)
  assert.deepEqual(changed.keys[1], { time: 1, pose: { spine: [40, 0, 0] }, ease: 'out' })
  const added = withKey(script, 0.5, { head: [10, 0, 0] })
  assert.deepEqual(added.keys.map(key => key.time), [0, 0.5, 1, 2])
  // Past the end is the end, and the key already there.
  assert.equal(withKey(script, 9, {}).keys.length, 3)
  assert.equal(withKey(script, 9, {}).keys.at(-1)?.time, 2)
  assert.equal(script.keys.length, 3)
})

test('a key at the end of a motion whose length is not on a frame stays inside it', () => {
  const odd = { ...script, duration: 1.25, keys: [{ time: 0, pose: {} }, { time: 1, pose: {} }] }
  assert.deepEqual(closed(odd).keys.map(key => key.time), [0, 1, 1.25])
  const walk = { ...script, duration: 32 / 30, keys: [{ time: 0, pose: {} }] }
  assert.ok(withKey(walk, 32 / 30, {}).keys[1].time <= walk.duration)
  assert.equal(withKey(withKey(odd, 1.25, {}), 1.25, { spine: [1, 0, 0] }).keys.length, 3)
})

test('a key can be taken away, but never the only one', () => {
  assert.deepEqual(withoutKey(script, 1).keys.map(key => key.time), [0, 2])
  assert.equal(withoutKey({ ...script, keys: [script.keys[0]] }, 0).keys.length, 1)
  assert.equal(withoutKey(script, 0.5), script)
  assert.equal(withEase(script, 2, 'hold').keys[2].ease, 'hold')
})

test('a new length keeps the timing in proportion and never puts two keys on one moment', () => {
  assert.deepEqual(withDuration(script, 4).keys.map(key => key.time), [0, 2, 4])
  const squeezed = withDuration({ ...script, duration: 2, keys: [0, 0.05, 1.95, 2].map(time => ({ time, pose: {} })) }, 0.2)
  for (let at = 1; at < squeezed.keys.length; at++) assert.ok(squeezed.keys[at].time > squeezed.keys[at - 1].time)
  assert.equal(squeezed.keys.at(-1)?.time, 0.2)
  assert.deepEqual(closed(script).keys.at(-1)?.pose, script.keys[0].pose)
})

test('a mirrored pose swaps the sides and turns the other way, and twice is where it began', () => {
  const pose = { hips: [0.1, -0.2, 0.3], spine: [10, 20, 30], leftArm: { hand: [1, 2, 3] }, rightLeg: { pitch: -20 } } as const
  const once = mirrored(pose as never)
  assert.deepEqual(once.hips, [-0.1, -0.2, 0.3])
  assert.deepEqual(once.spine, [10, -20, -30])
  assert.deepEqual(once.rightArm, { hand: [1, 2, 3] })
  assert.deepEqual(once.leftLeg, { pitch: -20 })
  assert.deepEqual(JSON.parse(JSON.stringify(mirrored(once))), JSON.parse(JSON.stringify(pose)))
})

test('a moment between two frames is between them, and past the end is the end', () => {
  const half = Math.SQRT1_2
  const track = { node: 1, bone: 'arm', rotations: [0, 0, 0, 1, half, 0, 0, half], translations: [0, 0, 0, 2, 0, 0] }
  const middle = sampleTrack(track, 2, 30, 0.5 / 30)
  assert.ok(Math.abs(Math.hypot(...middle.rotation) - 1) < 1e-9)
  assert.ok(Math.abs(middle.rotation[0] - Math.sin(Math.PI / 8)) < 1e-6)
  assert.deepEqual(middle.translation, [1, 0, 0])
  assert.deepEqual(sampleTrack(track, 2, 30, 9).translation, [2, 0, 0])
})

test('a character is listed once, with the version in use and the newest that has a skeleton', () => {
  const item = (assetId: string, familyId: string, revisionNumber: number, isCurrentRevision: boolean, hasSkeleton: boolean): CharacterListItem =>
    ({ assetId, familyId, name: familyId, revisionNumber, isCurrentRevision, hasSkeleton, jointCount: 0, clipCount: 0, createdAt: '' })
  const found = families([item('a1', 'Ada', 1, true, false), item('a2', 'Ada', 2, false, true), item('b1', 'Aaron', 1, true, false)])
  assert.deepEqual(found.map(family => family.name), ['Ada', 'Aaron'])
  assert.equal(found[0].working.assetId, 'a1')
  assert.equal(found[0].rigged?.assetId, 'a2')
  assert.deepEqual(keyAt(script, 0.99), 1)
})

test('a character being animated has an address that a refresh and Back return to', () => {
  const id = 'a1b2c3d4-0000-4000-8000-000000000001'
  assert.deepEqual(parseRoute(`/animate/${id}`, ''), { workspace: 'animate', characterId: id })
  assert.deepEqual(parseRoute('/animate', ''), { workspace: 'animate' })
  assert.equal(formatWorkspaceRoute('animate', undefined, undefined, id), `/animate/${id}`)
  assert.equal(formatWorkspaceRoute('animate'), '/animate')
  assert.equal(addressChange('/animate', `/animate/${id}`), 'push')
})
