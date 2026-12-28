import { test } from 'node:test'
import assert from 'node:assert/strict'
import { clipDefaults, rootAt, sharedPosition, type TranslationTrack } from '../src/sceneMotion.ts'

test('shared actor travel is removed once, even when a trim loops or a frame is sampled twice', () => {
  const track: TranslationTrack = { times: [0, 1], values: [1, 0, 2, 11, 2, -3], interpolation: 'LINEAR' }
  const carrier: TranslationTrack = { ...track, values: [0, 0, 0, 10, 0, -5] }
  const clock = { clipTime: .8, cycle: 2, phase: 'Looping' as const }
  const timing = { start: .2, end: 1, speed: 1, loop: true }
  const placement = rootAt(carrier, [0, 0, 0], timing, clock, 3, true)
  assert.deepEqual(placement.offset, [22, 0, -11])
  for (let i = 0; i < 2; i++) {
    assert.deepEqual(sharedPosition(track, [1, 0, 2], clock.clipTime, [8, 0, -4]), [1, 1.6, 2])
  }
})

test('the compiler video profile, or a clip seen to carry it, selects shared travel for a new binding', () => {
  assert.deepEqual(clipDefaults('coat_hero_video', 'run_recover_baked'), { motionVersion: 3, rootMotion: 'Offset' })
  assert.deepEqual(clipDefaults('coat_hero_video', 'run_recover_centered'), { motionVersion: 3, rootMotion: 'Hold' })
  assert.deepEqual(clipDefaults(undefined, 'run_recover_baked'), { motionVersion: 2, rootMotion: 'Hold' })
  assert.deepEqual(clipDefaults(undefined, 'Walk', true), { motionVersion: 3, rootMotion: 'Hold' })
})
