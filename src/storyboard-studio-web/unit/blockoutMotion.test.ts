import assert from 'node:assert/strict'
import { test } from 'node:test'
import { BLOCKOUT_MOTION_ADAPTER, describeBlockoutTake, videoEngines } from '../src/blockoutMotion.ts'
import type { BlockoutMotionPlanSummary } from '../src/types.ts'

const plan = (overrides: Partial<BlockoutMotionPlanSummary> = {}): BlockoutMotionPlanSummary => ({
  enabled: true,
  take: { jobId: 'job', assetId: 'take', bindingId: 'binding', framesPerSecond: 24, frameCount: 48, seconds: 2 },
  reencode: false,
  referenceFrames: 48,
  framesRead: 39,
  pictures: [],
  textOnly: [],
  ...overrides,
})

test('a take says how long it is and how much of it H3 follows', () => {
  assert.equal(describeBlockoutTake(plan()), '48 frames at 24 fps · 2 s · H3 follows its first 39 frames (1.63 s)')
})

test('a take at another rate says it is re-encoded to 24 fps first', () => {
  const thirty = plan({ take: { jobId: 'job', assetId: 'take', bindingId: 'binding', framesPerSecond: 30, frameCount: 60, seconds: 2 }, reencode: true })
  assert.equal(describeBlockoutTake(thirty), '60 frames at 30 fps · 2 s · re-encoded to 48 frames at 24 fps · H3 follows its first 39 frames (1.63 s)')
})

test('no take says nothing, and a refused take says only its length', () => {
  assert.equal(describeBlockoutTake(plan({ take: null })), undefined)
  const short = plan({ take: { jobId: 'job', assetId: 'take', bindingId: 'binding', framesPerSecond: 24, frameCount: 24, seconds: 1 }, framesRead: 0, refusal: 'Too short.' })
  assert.equal(describeBlockoutTake(short), '24 frames at 24 fps · 1 s')
})

test('the follow-motion engine is listed only while following, and only it', () => {
  const adapters = [{ id: 'comfyui-h3-video' }, { id: BLOCKOUT_MOTION_ADAPTER }, { id: 'local-proof' }]
  assert.deepEqual(videoEngines(adapters, true).map(item => item.id), [BLOCKOUT_MOTION_ADAPTER])
  assert.deepEqual(videoEngines(adapters, false).map(item => item.id), ['comfyui-h3-video', 'local-proof'])
})
