import { test } from 'node:test'
import assert from 'node:assert/strict'
import { betweenFeet, closed, families, journeyAt, keyAt, mirrored, sampleTrack, withDuration, withEase, withKey, withoutKey } from '../src/characterMotion.ts'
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

test('a loop that walks ends further on, however often looping is turned off and on', () => {
  const stand = { hips: [0, -0.03, 0], leftLeg: { foot: [0, 0, 0.3] }, rightLeg: { foot: [-0.01, 0, -0.4], pitch: -10 } }
  const walked = { hips: [0, -0.03, 1.5], leftLeg: { foot: [0, 0, 1.8] }, rightLeg: { foot: [-0.01, 0, 1.1], pitch: -10 } }
  const walk = { ...script, loop: true, keys: [{ time: 0, pose: stand }, { time: 2, pose: walked }] } as unknown as CharacterMotionScript
  const again = closed(closed({ ...walk, loop: false }))
  assert.ok(Math.abs(again.keys[1].pose.hips![2] - 1.5) < 1e-9 && Math.abs(again.keys[1].pose.rightLeg!.foot![2] - 1.1) < 1e-9)
  assert.equal(again.keys[1].pose.rightLeg?.pitch, -10)
  // The first key was changed, and the end is changed with it where it has got to.
  const bent = closed(withKey(walk, 0, { ...stand, spine: [20, 0, 0] } as never))
  assert.deepEqual([bent.keys[1].pose.spine, bent.keys[1].pose.hips![2]], [[20, 0, 0], 1.5])
  // One foot, or the hips, a little out of place at the end is what closing puts right. It is no reason to go back to the start.
  for (const change of [{ leftLeg: { foot: [0, 0, 1.75] } }, { hips: [0.05, -0.03, 1.5] }]) {
    const { pose } = closed({ ...walk, keys: [walk.keys[0], { time: 2, pose: { ...walked, ...change } }] } as unknown as CharacterMotionScript).keys[1]
    assert.deepEqual([pose.hips, pose.leftLeg?.foot, pose.rightLeg?.foot?.map(value => Number(value.toFixed(6)))], [[0, -0.03, 1.5], [0, 0, 1.8], [-0.01, 0, 1.1]])
  }
  // Hips that lean away over feet that stay are a loop left open, not a walk; and sideways is the same way for both feet.
  const lean = { ...walk, keys: [{ time: 0, pose: {} }, { time: 2, pose: { hips: [0, 0, 0.8] } }] } as unknown as CharacterMotionScript
  assert.deepEqual(closed(lean).keys[1].pose, {})
  const aside = { ...walk, keys: [{ time: 0, pose: {} }, { time: 2, pose: { hips: [1, 0, 0], leftLeg: { foot: [1, 0, 0] }, rightLeg: { foot: [-1, 0, 0] } } }] } as unknown as CharacterMotionScript
  assert.deepEqual([closed(aside).keys[1].pose.hips, closed(aside).keys[1].pose.rightLeg?.foot], [[1, 0, 0], [-1, 0, 0]])
})

test('the hips are placed over the feet, wherever those have walked to', () => {
  assert.deepEqual(betweenFeet({}), [0, 0])
  assert.deepEqual(betweenFeet({ hips: [0, 0, 5], leftLeg: { foot: [0.1, 0, 4] }, rightLeg: { foot: [0.3, 0, 5] } } as never).map(value => Number(value.toFixed(6))), [-0.1, 4.5])
  assert.deepEqual(betweenFeet({ leftLeg: { thigh: [0, -1, 0] }, rightLeg: { foot: [0, 0, 2] } } as never), [-0, 2].map(value => value + 0))
})

test('a journey is where it is between frames, and nowhere for a motion that stays', () => {
  const journey = [[0, 0], [0, 1], [0.5, 2]]
  assert.deepEqual(journeyAt(journey, 30, 1.5 / 30).map(value => Number(value.toFixed(6))), [0.25, 1.5])
  assert.deepEqual(journeyAt(journey, 30, Infinity), [0.5, 2])
  assert.deepEqual([journeyAt(undefined, 30, 1), journeyAt(null, 30, 1), journeyAt([], 30, 1)], [[0, 0], [0, 0], [0, 0]])
})
