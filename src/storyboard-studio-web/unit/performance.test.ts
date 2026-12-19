import assert from 'node:assert/strict'
import { test } from 'node:test'
import {
  addBeat, addContact, anchorIsStale, draftProblems, editBeat, editContact, isLocked, normalizePerformance, nudgeBeat,
  performanceStatus, pinPosition, pinRow, removeBeat, samePerformance, spanFromClip, startPerformance, withClipSpan,
} from '../src/performance.ts'
import type { SceneClipBindingSummary, SceneInstanceSummary, ScenePerformancePayloadV1, ScenePerformanceSummary } from '../src/types.ts'

const clip: SceneClipBindingSummary = {
  clipAssetId: 'figure-asset', clipName: 'Step forward', clipAssetName: 'Figure', start: 0, end: 2, speed: 1, time: 0, loop: false, rootMotion: 'Hold', motionVersion: 2,
}
const actor = { id: 'actor', name: 'Hall actor', assetId: 'figure-asset', revisionNumber: 1, clip } as unknown as SceneInstanceSummary
const door = { id: 'door', name: 'Door', assetId: null, revisionNumber: 0, clip: null } as unknown as SceneInstanceSummary
const instances = [actor, door]

const hall = (): ScenePerformancePayloadV1 => ({
  schema: 'framewright.performance/1', framesPerSecond: 24, durationFrames: 120,
  spans: [spanFromClip(clip, 120)],
  events: [
    { id: 'knock', name: 'Knock', frame: 48 }, { id: 'grip', name: 'Grip', frame: 42 },
    { id: 'release', name: 'Release', frame: 60 }, { id: 'plant', name: 'Rear foot plant', frame: 82 },
  ],
  contacts: [{ id: 'handle', effector: 'RightHand', propInstanceId: 'door', propAssetId: null, localTarget: [-0.35, 1, 0.03], startFrame: 42, endFrame: 60, toleranceMm: 10 }],
  cast: { identityMode: 'Unique person', characterReferenceId: null, wardrobeReferenceId: null },
  locks: { contactWindows: false, propAnchors: false, camera: false, timing: false, casting: false },
  rationale: 'HALL-010',
})

test('the span is the saved clip binding over the whole performance', () => {
  assert.deepEqual(spanFromClip(clip, 120), {
    id: 'clip', clipAssetId: 'figure-asset', clipName: 'Step forward', sourceIn: 0, sourceOut: 2, speed: 1, loop: false,
    rootMotion: 'Hold', motionVersion: 2, startFrame: 0, endFrame: 120,
  })
  // A binding saved before scene motion reports no version and plays as version 1.
  assert.equal(spanFromClip({ ...clip, motionVersion: undefined }, 48).motionVersion, 1)
  const longer = withClipSpan({ ...hall(), durationFrames: 96 }, { ...clip, end: 1.5 })
  assert.equal(longer.spans[0].endFrame, 96)
  assert.equal(longer.spans[0].sourceOut, 1.5)
})

test('a draft is compared as the service stores it, so reordering is not a change', () => {
  const stored = normalizePerformance(hall())
  assert.deepEqual(stored.events.map(event => event.frame), [42, 48, 60, 82])
  assert.ok(samePerformance(hall(), stored))
  assert.ok(samePerformance({ ...hall(), rationale: ' HALL-010 ' }, stored))
  assert.ok(!samePerformance(editBeat(hall(), 'knock', { frame: 50 }), stored))
  // A character reference means nothing unless the actor is that exact character.
  assert.equal(normalizePerformance({ ...hall(), cast: { identityMode: 'Anonymous', characterReferenceId: 'c', wardrobeReferenceId: '' } }).cast.characterReferenceId, null)
})

test('beats are added inside the timeline, nudged one frame at a time and held at its ends', () => {
  const started = startPerformance(hall())
  assert.deepEqual(started.events, [])
  assert.deepEqual(started.contacts, [])
  const one = addBeat(started)
  assert.deepEqual(one.events, [{ id: 'beat-1', name: 'Beat 1', frame: 60 }])
  const two = addBeat(one, 500)
  assert.equal(two.events[1].frame, 120)
  assert.equal(two.events[1].name, 'Beat 2')
  assert.equal(nudgeBeat(two, 'beat-1', 1).events[0].frame, 61)
  assert.equal(nudgeBeat(two, 'beat-1', -100).events[0].frame, 0)
  assert.equal(nudgeBeat(two, 'beat-2', 10).events[1].frame, 120)
  assert.equal(editBeat(two, 'beat-1', { frame: 47.6 }).events[0].frame, 48)
  assert.deepEqual(removeBeat(two, 'beat-1').events.map(event => event.id), ['beat-2'])
})

test('pins sit along the track and close beats take turns on three rows', () => {
  assert.equal(pinPosition(0, 120), '0.00%')
  assert.equal(pinPosition(48, 120), '40.00%')
  assert.equal(pinPosition(200, 120), '100.00%')
  const events = hall().events
  assert.deepEqual(['grip', 'knock', 'release', 'plant'].map(id => pinRow(events, id)), [0, 1, 2, 0])
})

test('a contact holds another object, and choosing it again takes the revision the scene holds', () => {
  const added = addContact(startPerformance(hall()), 'actor', instances)
  assert.equal(added.contacts[0].propInstanceId, 'door')
  assert.equal(added.contacts[0].effector, 'RightHand')
  assert.deepEqual(addContact(hall(), 'actor', [actor]), hall())
  const model = { ...door, assetId: 'door-model-r2' } as SceneInstanceSummary
  const repinned = [actor, model]
  assert.ok(anchorIsStale(hall().contacts[0], repinned))
  const chosen = editContact(hall(), 'handle', { propInstanceId: 'door' }, repinned)
  assert.equal(chosen.contacts[0].propAssetId, 'door-model-r2')
  assert.ok(!anchorIsStale(chosen.contacts[0], repinned))
  assert.equal(editContact(hall(), 'handle', { endFrame: 999 }, instances).contacts[0].endFrame, 120)
})

test('the panel says what the service would refuse before Save', () => {
  assert.deepEqual(draftProblems(hall(), 'actor', instances), [])
  assert.deepEqual(draftProblems(editBeat(hall(), 'knock', { name: 'grip' }), 'actor', instances), ['Two beats are called Grip.'])
  assert.deepEqual(draftProblems(editBeat(hall(), 'knock', { name: ' ' }), 'actor', instances), ['Every beat needs a name.'])
  assert.deepEqual(draftProblems({ ...hall(), durationFrames: 70 }, 'actor', instances), ['Rear foot plant at frame 82 is past the end.'])
  const self = { ...hall(), contacts: [{ ...hall().contacts[0], propInstanceId: 'actor' }] }
  assert.deepEqual(draftProblems(self, 'actor', instances), ['Right hand must hold another object, not the actor.'])
  const backwards = { ...hall(), contacts: [{ ...hall().contacts[0], startFrame: 60, endFrame: 42 }] }
  assert.deepEqual(draftProblems(backwards, 'actor', instances), ["Right hand's contact ends before it starts."])
  const twice = { ...hall(), contacts: [...hall().contacts, { ...hall().contacts[0], id: 'again', startFrame: 55, endFrame: 70 }] }
  assert.deepEqual(draftProblems(twice, 'actor', instances), ['Right hand would hold two places at once from frame 55.'])
  const exact = { ...hall(), cast: { identityMode: 'Exact character', characterReferenceId: null, wardrobeReferenceId: null } }
  assert.deepEqual(draftProblems(exact, 'actor', instances), ['Choose the character this actor is.'])
  const gone = { ...hall(), contacts: [{ ...hall().contacts[0], propInstanceId: 'lamp' }] }
  assert.deepEqual(draftProblems(gone, 'actor', instances), ['Right hand holds an object that is not in this scene.'])
})

test('a lock holds only once it is saved, and the status says what Save would do', () => {
  const projection = { source: 'Clip binding', revision: 0, payload: { ...hall(), locks: { ...hall().locks, timing: true } } } as ScenePerformanceSummary
  assert.equal(isLocked(projection, 'timing'), false)
  const saved = { ...projection, source: 'Performance', revision: 3 } as ScenePerformanceSummary
  assert.equal(isLocked(saved, 'timing'), true)
  assert.equal(isLocked(saved, 'camera'), false)
  assert.equal(performanceStatus(undefined, false), 'Reading the performance…')
  assert.equal(performanceStatus(projection, false), 'No performance yet · the clip plays as one span')
  assert.equal(performanceStatus(projection, true), 'New performance · not saved yet')
  assert.equal(performanceStatus(saved, false), 'Revision 3 · saved')
  assert.equal(performanceStatus(saved, true), 'Revision 3 · unsaved changes')
})
