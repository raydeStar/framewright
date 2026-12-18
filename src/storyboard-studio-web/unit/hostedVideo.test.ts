import assert from 'node:assert/strict'
import { test } from 'node:test'
import { BLOCKOUT_MOTION_ADAPTER, hostedEngineIds, offersFollow, shotVideoTakes, videoEngines } from '../src/blockoutMotion.ts'
import { describeConsent, describeHostedTake, describeUpload, formatBytes } from '../src/videoPlans.ts'
import type { HostedVideoConsentSummary, HostedVideoTakeSummary } from '../src/types.ts'

// Hosted destinations are known by the flag the server sets, never by id: Muse, and a second one only tests register.
const MUSE = 'meta-muse-video-2'
const OTHER = 'test-hosted-video'

const consent = (overrides: Partial<HostedVideoConsentSummary> = {}): HostedVideoConsentSummary => ({
  manifestId: 'm', manifestHash: 'h'.repeat(64), shotCode: 'HALL-010', provider: 'Meta', model: 'muse-video-2.0', endpointHost: 'api.meta.ai',
  files: [
    { role: 'guide', tag: '@Video1', name: 'hall-010-take-muse-1280x720-24fps', sentAs: 'guide.mp4', kind: 'video', assetId: 'g', bytes: 2_400_000, sha256: 'a'.repeat(64) },
    { role: 'look', tag: '@Image1', name: 'hall-010-start-draft.png', sentAs: 'look.png', kind: 'image', assetId: 'l', bytes: 812_000, sha256: 'b'.repeat(64) },
  ],
  totalBytes: 3_212_000, estimatedUsdCents: 80, pricingDate: '2026-12-17', notices: [], prompt: '@Video1', consentDigest: 'c'.repeat(64), canGenerate: true, blocked: null,
  ...overrides,
})

const take = (overrides: Partial<HostedVideoTakeSummary> = {}): HostedVideoTakeSummary => ({
  jobId: 'j', manifestId: 'm', manifestHash: 'h', state: 'Running', progress: 40, phase: 'Meta is making the take', error: null,
  remoteVideoId: 'video-7f3a', remoteStatus: 'in_progress', editingAssetId: null, editingUrl: null, originalAssetId: null, originalUrl: null,
  estimatedUsdCents: 80, actualUsage: null, stale: false, origin: '', createdAt: '2026-12-17T00:00:00Z', completedAt: null,
  profileId: MUSE, destination: 'Meta Muse Video 2', provider: 'Meta',
  ...overrides,
})

test('a hosted follow engine is never an ordinary video engine, and only follows, whichever destination it is', () => {
  const adapters = [{ id: 'comfyui-h3-video' }, { id: BLOCKOUT_MOTION_ADAPTER }, { id: MUSE, hosted: true }, { id: OTHER, hosted: true }]
  assert.deepEqual(videoEngines(adapters, false).map(item => item.id), ['comfyui-h3-video'])
  assert.deepEqual(videoEngines(adapters, true).map(item => item.id), [BLOCKOUT_MOTION_ADAPTER, MUSE, OTHER])
  assert.deepEqual(hostedEngineIds(adapters), [MUSE, OTHER])
  // An id alone does not make an engine hosted.
  assert.deepEqual(videoEngines([{ id: MUSE }], true), [])
})

test('follow is offered for H3 switched on, or for a hosted destination only when it can actually send', () => {
  assert.equal(offersFollow([{ id: BLOCKOUT_MOTION_ADAPTER, state: 'Protected', canDispatch: false }]), false)
  assert.equal(offersFollow([{ id: MUSE, hosted: true, state: 'PlanningOnly', canDispatch: false }]), false)
  assert.equal(offersFollow([{ id: MUSE, hosted: true, state: 'Ready', canDispatch: true }]), true)
  assert.equal(offersFollow([{ id: OTHER, hosted: true, state: 'Ready', canDispatch: true }]), true)
  assert.equal(offersFollow([{ id: BLOCKOUT_MOTION_ADAPTER, state: 'Ready', canDispatch: true }]), true)
})

test('a hosted take never becomes the shot video the take list promotes', () => {
  const jobs = [{ id: 'h3', adapterId: BLOCKOUT_MOTION_ADAPTER }, { id: 'muse', adapterId: MUSE }, { id: 'other', adapterId: OTHER }, { id: 'plain' }]
  assert.deepEqual(shotVideoTakes(jobs, [MUSE, OTHER]).map(item => item.id), ['h3', 'plain'])
})

test('the consent names every file by tag, role, sent name, size and hash, and the estimate with its date', () => {
  assert.equal(formatBytes(900), '900 B')
  assert.equal(formatBytes(812_000), '793.0 KB')
  assert.deepEqual(describeUpload(consent().files[0]), { label: '@Video1 · guide', detail: 'sent as guide.mp4 · from hall-010-take-muse-1280x720-24fps · 2.3 MB · sha256 aaaaaaaa' })
  assert.equal(describeConsent(consent()), '2 files (3.1 MB) to api.meta.ai · about $0.80 an attempt (planning assumption, 2026-12-17)')
})

test('a hosted take says its own state first and the provider status as given', () => {
  assert.equal(describeHostedTake(take()), '40% · Meta: in_progress (video-7f3a)')
  assert.equal(describeHostedTake(take({ state: 'Queued', remoteVideoId: null })), 'Waiting to upload')
  assert.equal(describeHostedTake(take({ state: 'Completed', remoteStatus: 'completed', stale: true })), 'Ready to review · not current · not approved · Meta: completed (video-7f3a) · the shot changed after it was sent')
  assert.equal(describeHostedTake(take({ state: 'Failed', remoteStatus: 'failed' })), 'Failed · Meta: failed (video-7f3a)')
  // The provider is the take's own, not Meta's by default.
  assert.equal(describeHostedTake(take({ profileId: OTHER, destination: 'Test hosted video', provider: 'Test provider' })), '40% · Test provider: in_progress (video-7f3a)')
})
