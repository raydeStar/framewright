import { test } from 'node:test'
import assert from 'node:assert/strict'
import { describeView, ringPoint, snapRotate, straightOn, tilts, turn, zooms } from '../src/newAngle.ts'

test('a turn snaps to the nearest 45 degrees and stays within one circle', () => {
  assert.equal(snapRotate(0), 0)
  assert.equal(snapRotate(22), 0)
  assert.equal(snapRotate(23), 45)
  assert.equal(snapRotate(-45), 315)
  assert.equal(snapRotate(360), 0)
  assert.equal(snapRotate(400), 45)
})

test('stepping around the subject wraps at the back and the front', () => {
  assert.equal(turn(straightOn, -1).rotate, 315)
  assert.equal(turn(turn(straightOn, 4), 4).rotate, 0)
  assert.equal(turn(straightOn, 1).tilt, 'Level')
})

test('the view reads in the LoRA\'s own words', () => {
  assert.equal(describeView(straightOn), 'front view, eye-level shot, medium shot')
  assert.equal(describeView({ rotate: 180, tilt: 'Top', zoom: 'Close' }), 'back view, high-angle shot, close-up')
  assert.equal(describeView({ rotate: 45, tilt: 'Low', zoom: 'Wide' }), 'front-right quarter view, low-angle shot, wide shot')
})

test('each height and distance has the LoRA\'s own words, and no two share them', () => {
  // The same words the server freezes into the packet (NewAngle.cs).
  assert.deepEqual(tilts.map(tilt => [tilt.value, tilt.words]), [
    ['Low', 'low-angle shot'], ['Level', 'eye-level shot'], ['High', 'elevated shot'], ['Top', 'high-angle shot'],
  ])
  assert.deepEqual(zooms.map(zoom => [zoom.value, zoom.words]), [['Wide', 'wide shot'], ['Medium', 'medium shot'], ['Close', 'close-up']])
  assert.equal(new Set(tilts.map(tilt => tilt.words)).size, tilts.length)
  assert.equal(new Set(zooms.map(zoom => zoom.words)).size, zooms.length)
})

test('the front sits nearest the viewer and the subject\'s right on the viewer\'s left', () => {
  const front = ringPoint(0, 10), right = ringPoint(90, 10), back = ringPoint(180, 10)
  assert.ok(front.y > 9.9 && Math.abs(front.x) < 1e-9)
  assert.ok(right.x < -9.9)
  assert.ok(back.y < -9.9)
})
