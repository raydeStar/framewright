import assert from 'node:assert/strict'
import { test } from 'node:test'
import { spanFromClip } from '../src/performance.ts'
import {
  changedRange, changesLocks, preservedLocksLine, proposalHeadline, proposalOriginLabel, proposalsInReviewOrder, proposalStateLabel, rangeProblem,
} from '../src/performanceProposals.ts'
import type { SceneClipBindingSummary, ScenePerformancePayloadV1, ScenePerformanceProposalSummary } from '../src/types.ts'

const clip: SceneClipBindingSummary = {
  clipAssetId: 'figure-asset', clipName: 'Step forward', clipAssetName: 'Figure', start: 0, end: 2, speed: 1, time: 0, loop: false, rootMotion: 'Hold', motionVersion: 2,
}

// HALL-010: grip 42, knock 48, release 60, plant 82, the right hand on the door from 42 to 60.
const hall = (): ScenePerformancePayloadV1 => ({
  schema: 'framewright.performance/1', framesPerSecond: 24, durationFrames: 120,
  spans: [spanFromClip(clip, 120)],
  events: [
    { id: 'grip', name: 'Grip', frame: 42 }, { id: 'knock', name: 'Knock', frame: 48 },
    { id: 'release', name: 'Release', frame: 60 }, { id: 'plant', name: 'Rear foot plant', frame: 82 },
  ],
  contacts: [{ id: 'handle', effector: 'RightHand', propInstanceId: 'door', propAssetId: null, localTarget: [-0.35, 1, 0.03], startFrame: 42, endFrame: 60, toleranceMm: 10 }],
  cast: { identityMode: 'Unique person', characterReferenceId: null, wardrobeReferenceId: null },
  locks: { contactWindows: false, propAnchors: false, camera: true, timing: false, casting: false },
  rationale: 'The hand closes on the handle, the knock lands, the hand lets go, one step back.',
})

const moved = (payload: ScenePerformancePayloadV1, id: string, frame: number) =>
  ({ ...payload, events: payload.events.map(event => event.id === id ? { ...event, frame } : event) })

test('a moved beat needs a range holding its old and new frame, and nothing else', () => {
  const before = hall()
  assert.deepEqual(changedRange(before, moved(before, 'knock', 50)), [48, 50])
  assert.deepEqual(changedRange(before, moved(before, 'plant', 76)), [76, 82])
  // Two beats moved far apart need a range that spans both.
  assert.deepEqual(changedRange(before, moved(moved(before, 'grip', 40), 'plant', 90)), [40, 90])
  // A renamed beat touches its own frame; an added or removed one touches where it is or was.
  assert.deepEqual(changedRange(before, { ...before, events: before.events.map(e => e.id === 'release' ? { ...e, name: 'Let go' } : e) }), [60, 60])
  assert.deepEqual(changedRange(before, { ...before, events: [...before.events, { id: 'look', name: 'Look back', frame: 100 }] }), [100, 100])
  assert.deepEqual(changedRange(before, { ...before, events: before.events.filter(e => e.id !== 'grip') }), [42, 42])
  assert.equal(changedRange(before, hall()), undefined)
})

test('a contact touches its whole window when its hold changes, and only its moved edges when just its window moves', () => {
  const before = hall()
  const handle = before.contacts[0]
  assert.deepEqual(changedRange(before, { ...before, contacts: [{ ...handle, endFrame: 58 }] }), [58, 60])
  assert.deepEqual(changedRange(before, { ...before, contacts: [{ ...handle, startFrame: 44 }] }), [42, 44])
  assert.deepEqual(changedRange(before, { ...before, contacts: [{ ...handle, startFrame: 44, endFrame: 62 }] }), [42, 62])
  assert.deepEqual(changedRange(before, { ...before, contacts: [{ ...handle, localTarget: [-0.3, 1, 0.03] }] }), [42, 60])
  assert.deepEqual(changedRange(before, { ...before, contacts: [{ ...handle, toleranceMm: 5, endFrame: 64 }] }), [42, 64])
  assert.deepEqual(changedRange(before, { ...before, contacts: [] }), [42, 60])
  // The same point written afresh is no change at all.
  assert.equal(changedRange(before, { ...before, contacts: [{ ...handle, localTarget: [...handle.localTarget] }] }), undefined)
})

test('the note, the cast, the rate and the length belong to every frame', () => {
  const before = hall()
  assert.deepEqual(changedRange(before, { ...before, rationale: 'Another note.' }), [0, 120])
  assert.deepEqual(changedRange(before, { ...before, cast: { ...before.cast, identityMode: 'Anonymous' } }), [0, 120])
  assert.deepEqual(changedRange(before, { ...before, durationFrames: 140, spans: [spanFromClip(clip, 140)] }), [0, 140])
})

test('a lock change is named before the service has to refuse it', () => {
  const before = hall()
  assert.equal(changesLocks(before, moved(before, 'knock', 50)), false)
  assert.equal(changesLocks(before, { ...before, locks: { ...before.locks, timing: true } }), true)
})

test('a range runs inside the performance, first frame first, in whole frames', () => {
  assert.equal(rangeProblem(40, 64, 120), undefined)
  assert.equal(rangeProblem(0, 120, 120), undefined)
  assert.equal(rangeProblem(64, 40, 120), 'A range starts at or before the frame it ends on.')
  assert.equal(rangeProblem(-1, 40, 120), 'A range runs inside frames 0 to 120.')
  assert.equal(rangeProblem(40, 121, 120), 'A range runs inside frames 0 to 120.')
  assert.equal(rangeProblem(40.5, 64, 120), 'A range runs between whole frames.')
})

const proposal = (over: Partial<ScenePerformanceProposalSummary>): ScenePerformanceProposalSummary => ({
  id: 'p', sceneId: 's', instanceId: 'a', instanceName: 'Hall actor', baseSceneVersion: 2, baseRevision: 1, basePayloadHash: 'h',
  rangeStart: 40, rangeEnd: 64, observedTime: null, camera: null, origin: 'webmcp', rationale: '', state: 'Pending', staleReason: null,
  payload: hall(), payloadHash: 'h2',
  diff: { changes: ['Knock: frame 48 → 50.'], events: [], contacts: [], spans: [], preservedLocks: ['camera'], unchangedOutsideRange: true },
  appliedRevision: null, createdAt: '2026-12-17T10:00:00Z', decidedAt: null, ...over,
})

test('a proposal says who made it, what it does, where, and where it stands', () => {
  assert.equal(proposalOriginLabel('manual'), 'You, in this panel')
  assert.equal(proposalOriginLabel('mcp'), 'Agent · server MCP')
  assert.equal(proposalOriginLabel('webmcp'), 'Browser agent · WebMCP')
  // An origin this build does not know is shown as stored, not passed off as one it does.
  assert.equal(proposalOriginLabel('importer'), 'importer')

  assert.equal(proposalHeadline(proposal({})), 'Knock: frame 48 → 50 · frames 40–64')
  assert.equal(proposalHeadline(proposal({ diff: { ...proposal({}).diff, changes: ['a.', 'b.', 'c.'] } })), '3 changes · frames 40–64')

  assert.equal(proposalStateLabel(proposal({})), 'Waiting for review · made on revision 1')
  assert.equal(proposalStateLabel(proposal({ state: 'Applied', appliedRevision: 2 })), 'Applied as revision 2')
  assert.equal(proposalStateLabel(proposal({ state: 'Rejected' })), 'Rejected · nothing was written')
  assert.equal(proposalStateLabel(proposal({ state: 'Stale' })), 'Stale · made on revision 1, which is no longer the newest')

  assert.equal(preservedLocksLine(['camera', 'casting']), 'Keeps every locked value: camera, casting.')
  assert.equal(preservedLocksLine([]), 'Nothing is locked on the revision it was made on.')
})

test('proposals that still need a decision come first, newest first', () => {
  const ordered = proposalsInReviewOrder([
    proposal({ id: 'applied', state: 'Applied', createdAt: '2026-12-17T12:00:00Z' }),
    proposal({ id: 'old', createdAt: '2026-12-17T09:00:00Z' }),
    proposal({ id: 'stale', state: 'Stale', createdAt: '2026-12-17T11:00:00Z' }),
    proposal({ id: 'new', createdAt: '2026-12-17T10:00:00Z' }),
    proposal({ id: 'rejected', state: 'Rejected', createdAt: '2026-12-17T08:00:00Z' }),
  ])
  assert.deepEqual(ordered.map(item => item.id), ['new', 'old', 'stale', 'applied', 'rejected'])
})
