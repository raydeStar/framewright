import assert from 'node:assert/strict'
import { test } from 'node:test'
import { choiceIsSaved, describeEstimate, describeGuideTake, describeLostFrames, describePlanGuide, describeSend, initialDestination, planStatusLabel } from '../src/videoPlans.ts'
import type { ShotVideoChoiceSummary, VideoGuideTakeSummary, VideoPlanSummary } from '../src/types.ts'

const plan = (overrides: Partial<VideoPlanSummary> = {}): VideoPlanSummary => ({
  profileId: 'comfyui-h3-blockout-motion', name: 'MiniMax H3 · follow this performance', shortName: 'H3', model: 'H3', locality: 'Local',
  status: 'Ready', remedy: null, followsPerformance: true, canPrepare: true, prepareNote: null,
  intentDigest: 'i'.repeat(64), profileDigest: 'p'.repeat(64), planDigest: 'd'.repeat(64),
  guideHash: 'a'.repeat(64), guideFrames: 120, guideFramesRead: 107, unreadGuideFrames: 13, transformation: null,
  nativeWidth: 992, nativeHeight: 416, framesPerSecond: 24, outputFrames: 124, outputSeconds: 5.167, deliveryFrames: 120,
  deliveryWidth: 2304, deliveryHeight: 960, deliveryConversion: '', sends: [], wordsOnly: [], unsupported: [], exposure: '', approvals: [],
  seed: true, estimatedUsdCents: 0, pricingDate: null, retention: null, adapterId: 'comfyui-h3-blockout-motion',
  ...overrides,
})
const muse = plan({ profileId: 'meta-muse-video-2', shortName: 'Muse Video 2', locality: 'Remote', status: 'NeedsDecision', canPrepare: false, guideFramesRead: 120, unreadGuideFrames: 0, estimatedUsdCents: 80, pricingDate: '2026-12-17', seed: false, adapterId: null })
const stills = plan({ profileId: 'comfyui-h3-video', shortName: 'H3 from stills', status: 'Unavailable', followsPerformance: false, canPrepare: false, guideFrames: 0, guideFramesRead: 0, unreadGuideFrames: 0, estimatedUsdCents: null })
const take: VideoGuideTakeSummary = {
  renderJobId: 'take-1', assetId: 'video-1', contentHash: '626b3dc5aa'.padEnd(64, '0'), bindingId: 'binding', sceneVersion: 3, bindingShotVersion: 2,
  framesPerSecond: 24, frameCount: 120, seconds: 5, pinned: true, newest: false,
}

test('a destination says how much of the guide it follows, and which frames it never reaches', () => {
  assert.equal(describePlanGuide(plan()), '120 frames at 24 fps · 5 s · H3 follows its first 107 frames (4.46 s)')
  assert.equal(describeLostFrames(plan()), 'Guide frames 107–119 (13) are not followed.')
  assert.equal(describePlanGuide(muse), '120 frames at 24 fps · 5 s · Muse Video 2 follows all 120 frames')
  assert.equal(describeLostFrames(muse), undefined)
  // An image-only destination receives no guide at all.
  assert.equal(describePlanGuide(stills), undefined)
})

test('status says when a destination can only be planned here', () => {
  assert.equal(planStatusLabel(plan()), 'Ready')
  assert.equal(planStatusLabel(muse), 'Needs decision · planning only')
  assert.equal(planStatusLabel(stills), 'Unavailable')
})

test('the estimate is a local no-charge or a dated price that spends nothing yet', () => {
  assert.equal(describeEstimate(plan()), 'No charge: it runs on this computer.')
  assert.equal(describeEstimate(muse), 'About $0.80 an attempt (prices as of 2026-12-17). Nothing is spent until a separate approval.')
  assert.equal(describeEstimate(stills), undefined)
})

test('each file is named by its tag, or by its role where the destination has no tags', () => {
  assert.deepEqual(describeSend({ role: 'guide', kind: 'video', name: 'Blockout take · 120 frames at 24 fps', tag: '<Video 1>', silent: true }), { label: '<Video 1>', detail: 'Blockout take · 120 frames at 24 fps · silent' })
  assert.deepEqual(describeSend({ role: 'look', kind: 'image', name: 'Start frame', tag: null, silent: false }), { label: 'Look', detail: 'Start frame' })
})

test('the panel opens on the saved destination, else the first it can prepare, and never on an image-only one', () => {
  assert.equal(initialDestination([plan(), muse, stills], 'meta-muse-video-2'), 'meta-muse-video-2')
  assert.equal(initialDestination([plan(), muse, stills], undefined), 'comfyui-h3-blockout-motion')
  assert.equal(initialDestination([plan(), muse, stills], 'comfyui-h3-video'), 'comfyui-h3-blockout-motion')
  assert.equal(initialDestination([plan({ status: 'Unavailable' }), muse, stills], undefined), 'comfyui-h3-blockout-motion')
  // Whatever order the destinations arrive in, an image-only one is never the first shown when another can follow.
  assert.equal(initialDestination([stills, muse, plan()], undefined), 'comfyui-h3-blockout-motion')
  assert.equal(initialDestination([stills, muse], undefined), 'meta-muse-video-2')
  assert.equal(initialDestination([stills], undefined), 'comfyui-h3-video')
})

test('a take lists its length, scene, short hash and whether it is pinned or newest', () => {
  assert.equal(describeGuideTake(take), '120 frames at 24 fps · 5 s · scene v3 · 626b3dc5 · pinned')
  assert.equal(describeGuideTake({ ...take, pinned: false, newest: true }), '120 frames at 24 fps · 5 s · scene v3 · 626b3dc5 · newest')
})

test('the choice is saved only when the same take, video and destination are stored', () => {
  const choice: ShotVideoChoiceSummary = { revision: 2, mode: 'FollowPerformance', renderJobId: 'take-1', assetId: 'video-1', contentHash: take.contentHash, bindingId: 'binding', fromFrame: 0, toFrame: 120, destinationId: 'meta-muse-video-2' }
  assert.equal(choiceIsSaved(choice, take, 'meta-muse-video-2'), true)
  assert.equal(choiceIsSaved(choice, take, 'comfyui-h3-blockout-motion'), false)
  assert.equal(choiceIsSaved(choice, { ...take, renderJobId: 'take-2' }, 'meta-muse-video-2'), false)
  assert.equal(choiceIsSaved(choice, { ...take, contentHash: 'b'.repeat(64) }, 'meta-muse-video-2'), false)
  assert.equal(choiceIsSaved(null, take, 'meta-muse-video-2'), false)
})
