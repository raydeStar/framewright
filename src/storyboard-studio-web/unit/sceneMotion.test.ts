import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { clockAt, place, rootAt, type TranslationTrack, type Vec3 } from '../src/sceneMotion.ts'

interface GoldenTrack { interpolation: 'LINEAR' | 'STEP'; rest: Vec3; times: number[]; values: Vec3[] }
interface GoldenCase {
  name: string
  track: string
  binding: { start: number; end: number; speed: number; loop: boolean; rootMotion: 'Hold' | 'Offset'; motionVersion: number }
  instance: { position: Vec3; rotation: Vec3; scale: Vec3 }
  time: number
  mode: 'strict' | 'scene'
  expect: { error: true } | { clipTime: number; cycle: number; phase: string; rootPose: Vec3; objectPosition: Vec3; pelvis: Vec3 }
}

// The same file the service's SceneMotionGoldenVectorTests reads.
const golden = JSON.parse(readFileSync(new URL('../../../fixtures/motion/scene-motion.golden.json', import.meta.url), 'utf8')) as {
  tolerance: number; tracks: Record<string, GoldenTrack>; cases: GoldenCase[]
}

const near = (actual: number[], expected: number[], label: string) => {
  assert.equal(actual.length, expected.length, label)
  actual.forEach((value, index) => assert.ok(Math.abs(value - expected[index]) <= golden.tolerance,
    `${label}[${index}]: ${value} is not ${expected[index]}`))
}

test('the golden vectors cover every rule they are meant to hold', () => {
  const names = golden.cases.map(item => item.name)
  assert.ok(golden.cases.length >= 25)
  for (const needed of ['loop seam', 'nonzero trim', 'turned and doubled', 'STEP: exactly on a key', 'shortened clip', 'legacy:', 'strict:'])
    assert.ok(names.some(name => name.includes(needed)), needed)
})

for (const item of golden.cases) {
  test(item.name, () => {
    const source = golden.tracks[item.track]
    const track: TranslationTrack = { interpolation: source.interpolation, times: source.times, values: source.values.flat() }
    const timing = { start: item.binding.start, end: item.binding.end, speed: item.binding.speed, loop: item.binding.loop }
    const clocked = clockAt(timing, item.time, item.mode)
    if ('error' in item.expect) {
      assert.equal(clocked.ok, false)
      return
    }
    assert.ok(clocked.ok, clocked.ok ? '' : clocked.error)
    const { clock } = clocked
    near([clock.clipTime], [item.expect.clipTime], 'clip time')
    assert.equal(clock.cycle, item.expect.cycle)
    assert.equal(clock.phase, item.expect.phase)

    const root = rootAt(track, source.rest, timing, clock, item.binding.motionVersion, item.binding.rootMotion === 'Offset')
    near(root.pose, item.expect.rootPose, 'root pose')
    const { position, rotation, scale } = item.instance
    near(place(position, rotation, scale, root.offset), item.expect.objectPosition, 'object position')
    near(place(position, rotation, scale, [root.pose[0] + root.offset[0], root.pose[1] + root.offset[1], root.pose[2] + root.offset[2]]),
      item.expect.pelvis, 'pelvis')
  })
}

test('a loop seam a whisker either side of the end agrees with the seam itself on the distance', () => {
  const track: TranslationTrack = { interpolation: 'LINEAR', times: [0, 1, 2], values: [0, 0.95, 0, 0, 0.95, 0.3, 0, 0.95, 0.6] }
  const timing = { start: 0, end: 2, speed: 1, loop: true }
  const travelled = (time: number) => {
    const clocked = clockAt(timing, time, 'scene')
    assert.ok(clocked.ok)
    return rootAt(track, [0, 0.95, 0], timing, clocked.clock, 2, true).offset[2]
  }
  for (const seam of [2, 4, 6, 600]) {
    assert.ok(Math.abs(travelled(seam - 1e-9) - travelled(seam)) < 1e-6, `before ${seam}`)
    assert.ok(Math.abs(travelled(seam + 1e-9) - travelled(seam)) < 1e-6, `after ${seam}`)
  }
})
