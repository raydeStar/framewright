import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { PERSON_JOINTS, PERSON_POSES, POSE_ANGLES, poseAngles, poseWords, presetTurns, resolveTurns, turnJoint } from '../src/scenePoses.ts'

test('the studio offers exactly the poses the service accepts, in the same order', () => {
  const service = readFileSync(fileURLToPath(new URL('../../StoryboardStudio.Api/Services/SceneService.cs', import.meta.url)), 'utf8')
  const declared = /SupportedPoses = \[([^\]]+)\]/.exec(service)
  assert.ok(declared, 'SceneService declares SupportedPoses')
  const names = [...declared[1].matchAll(/"([^"]+)"/g)].map(match => match[1])
  assert.deepEqual(names, [...PERSON_POSES])
})

test('every pose turns only finite amounts at known joints', () => {
  for (const pose of PERSON_POSES) {
    for (const turn of Object.values(POSE_ANGLES[pose])) {
      assert.equal(turn.length, 3)
      assert.ok(turn.every(Number.isFinite), pose)
    }
  }
})

test('an unknown or missing pose stands in Neutral', () => {
  assert.equal(poseAngles('Dancing'), POSE_ANGLES.Neutral)
  assert.equal(poseAngles(null), POSE_ANGLES.Neutral)
  assert.equal(poseAngles('Seated'), POSE_ANGLES.Seated)
})

test('a custom pose stores the joints the service stores, in the same order', () => {
  const service = readFileSync(fileURLToPath(new URL('../../StoryboardStudio.Api/Services/PersonPose.cs', import.meta.url)), 'utf8')
  const declared = /Joints =\s*\[([^\]]+)\]/.exec(service)
  assert.ok(declared, 'PersonPose declares Joints')
  assert.deepEqual([...declared[1].matchAll(/"([^"]+)"/g)].map(match => match[1]), [...PERSON_JOINTS])
})

test('a preset written out turns every joint, at rest where the preset lists none', () => {
  const pointing = presetTurns('Pointing')
  assert.deepEqual(Object.keys(pointing), [...PERSON_JOINTS])
  assert.deepEqual(pointing.rightShoulder, [-1.5, 0, 0])
  assert.deepEqual(pointing.leftKnee, [0, 0, 0])
  // Writing it out copies: turning the copy leaves the preset table alone.
  pointing.rightShoulder[0] = 9
  assert.deepEqual(POSE_ANGLES.Pointing.rightShoulder, [-1.5, 0, 0])
})

test('turning one joint keeps the rest of the figure and rounds as the service stores', () => {
  const turned = turnJoint('Pointing', null, 'leftElbow', [-0.123456789, 0, 0])
  assert.ok(turned)
  assert.deepEqual(turned.leftElbow, [-0.1235, 0, 0])
  assert.deepEqual(turned.rightShoulder, [-1.5, 0, 0])
  // A turn past half a revolution is the same turn the short way round.
  assert.ok(Math.abs(turnJoint('Neutral', null, 'neck', [0, 2 * Math.PI + 0.25, 0])!.neck[1] - 0.25) < 1e-9)
  // Back at the preset, the pose is a name again rather than eleven numbers.
  assert.equal(turnJoint('Pointing', turned, 'leftElbow', [0, 0, 0]), null)
  // Whatever is missing from a partial pose is the preset's own turn.
  assert.deepEqual(resolveTurns('Seated', { neck: [0, 0.5, 0] }).leftKnee, POSE_ANGLES.Seated.leftKnee)
})

test('a custom pose reads as the preset it is closest to and the limbs that differ', () => {
  assert.equal(poseWords('Pointing', null), 'pointing pose')
  assert.equal(poseWords('Dancing', null), 'neutral pose')
  assert.equal(poseWords('Pointing', turnJoint('Pointing', null, 'leftShoulder', [-1.2, 0, 0.3])), 'custom pose close to pointing, with the left arm moved')
  const kicked = turnJoint('Neutral', turnJoint('Neutral', null, 'rightKnee', [0.6, 0, 0]), 'neck', [0, 0.6, 0])
  assert.equal(poseWords('Neutral', kicked), 'custom pose close to neutral, with the head and right leg moved')
  // A pose turned all the way into another preset is told as that preset.
  assert.equal(poseWords('Walking', presetTurns('Kneeling')), 'kneeling pose')
  // Standing or lying is settled first: an arm raised overhead, as a prone
  // figure's arms are, leaves a standing figure close to its standing preset.
  assert.equal(poseWords('Pointing', turnJoint('Pointing', null, 'leftShoulder', [-3, 0, 0.12])), 'custom pose close to pointing, with the left arm moved')
})
