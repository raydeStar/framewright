import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { Box3, Euler, MeshBasicMaterial, Object3D, PerspectiveCamera, Vector3 } from 'three'
import { buildMannequin } from '../src/components/sceneMannequin.ts'
import { PERSON_JOINTS, PERSON_POSES, describeCustomPose, presetTurns, type JointTurns } from '../src/scenePoses.ts'
import { orbitCameraPosition } from '../src/sceneFraming.ts'
import { blockoutPairEndpoints, describeBlockingObject, describeBlockoutPair, describeEngineLoad, describeExistingRender, describePlacement, describeStartDraft, describeStillAge, pickEngine } from '../src/sceneBlocking.ts'
import type { GenerationPreflightReference, ReferenceSummary, SceneBlockingObjectSummary, SceneBlockoutEngineSummary, SceneBlockoutPairSummary } from '../src/types.ts'

/**
 * The service describes a scene still to the generator from its frozen
 * snapshot (SceneFraming.cs), never from the browser. This fixture is the
 * contract between the two: here it is held to what three.js and the stand-in
 * figure actually draw, and SceneBlockingTests.cs holds the service's own
 * geometry to the same numbers. If the viewport's camera or figure changes,
 * this test fails until the fixture, and the service with it, agree again.
 */
type Fixture = {
  personExtents: Record<string, number[]>
  poseTurns: Record<string, JointTurns>
  customPoses: { name: string; pose: string; joints: JointTurns; extents: number[]; nearest: string; changed: string[] }[]
  cases: {
    name: string
    camera: { yaw: number; pitch: number; distance: number; target: number[]; fieldOfView: number }
    delivery: number[]; position: number[]; rotation: number[]; scale: number[]
    corners: { local: number[]; view: number[]; frame: number[] | null }[]
  }[]
}
const fixture = JSON.parse(readFileSync(new URL('../../../fixtures/scene-blocking/projection.json', import.meta.url), 'utf8')) as Fixture
// The fixture rounds to six decimals. A corner a few centimetres from the lens
// projects far outside the frame and magnifies that rounding, so the tolerance
// scales with the value.
const close = (actual: number, expected: number, label: string) =>
  assert.ok(Math.abs(actual - expected) < 1e-5 * Math.max(1, Math.abs(expected)), `${label}: ${actual} is not ${expected}`)

test('every pose the studio offers has extents, measured from the figure the viewport draws', () => {
  assert.deepEqual(Object.keys(fixture.personExtents).sort(), [...PERSON_POSES].sort())
  for (const pose of PERSON_POSES) {
    const figure = buildMannequin(1, pose, new MeshBasicMaterial())
    figure.updateMatrixWorld(true)
    const bounds = new Box3().setFromObject(figure)
    const measured = [bounds.min.x, bounds.min.y, bounds.min.z, bounds.max.x, bounds.max.y, bounds.max.z]
    measured.forEach((value, index) => close(value, fixture.personExtents[pose][index], `${pose} extent ${index}`))
    // Every pose rests its lowest point half its height below its origin.
    close(bounds.min.y, -0.5, `${pose} floor`)
  }
})

test('every preset turns the joints the fixture gives the service', () => {
  assert.deepEqual(Object.keys(fixture.poseTurns), [...PERSON_POSES])
  for (const pose of PERSON_POSES) assert.deepEqual(fixture.poseTurns[pose], presetTurns(pose), pose)
})

test('a custom pose is measured and told as the viewport draws it', () => {
  assert.ok(fixture.customPoses.some(item => item.nearest !== item.pose), 'a case is told as a preset other than the one it started from')
  assert.ok(fixture.customPoses.some(item => item.changed.length === 0), 'a case matches a preset exactly')
  for (const item of fixture.customPoses) {
    assert.deepEqual(Object.keys(item.joints), [...PERSON_JOINTS], item.name)
    const figure = buildMannequin(1, item.pose, new MeshBasicMaterial(), item.joints)
    figure.updateMatrixWorld(true)
    const bounds = new Box3().setFromObject(figure)
    const measured = [bounds.min.x, bounds.min.y, bounds.min.z, bounds.max.x, bounds.max.y, bounds.max.z]
    measured.forEach((value, index) => close(value, item.extents[index], `${item.name} extent ${index}`))
    close(bounds.min.y, -0.5, `${item.name} floor`)
    assert.deepEqual(describeCustomPose(item.joints), { preset: item.nearest, changed: item.changed }, item.name)
  }
})

test('every fixture corner is where three.js puts it through the shot camera at the delivery aspect', () => {
  assert.ok(fixture.cases.some(item => item.corners.every(corner => corner.frame === null)), 'a case lies wholly behind the camera')
  assert.ok(fixture.cases.some(item => item.corners.some(corner => corner.frame === null) && item.corners.some(corner => corner.frame !== null)), 'a case straddles the camera')
  assert.ok(fixture.cases.some(item => item.corners.some(corner => corner.frame !== null && corner.frame[0] < 0)), 'a case crosses a frame edge')
  for (const item of fixture.cases) {
    const camera = new PerspectiveCamera(item.camera.fieldOfView, item.delivery[0] / item.delivery[1], 0.01, 2000)
    camera.position.set(...orbitCameraPosition(item.camera))
    camera.lookAt(item.camera.target[0], item.camera.target[1], item.camera.target[2])
    camera.updateMatrixWorld(true)
    const object = new Object3D()
    object.position.fromArray(item.position)
    object.rotation.copy(new Euler(item.rotation[0], item.rotation[1], item.rotation[2]))
    object.scale.fromArray(item.scale)
    object.updateMatrixWorld(true)
    item.corners.forEach((corner, index) => {
      const world = new Vector3(...corner.local).applyMatrix4(object.matrixWorld)
      const view = world.clone().applyMatrix4(camera.matrixWorldInverse)
      ;[view.x, view.y, view.z].forEach((value, axis) => close(value, corner.view[axis], `${item.name} corner ${index} view ${axis}`))
      if (corner.frame === null) { assert.ok(view.z >= -0.01, `${item.name} corner ${index} is behind the camera`); return }
      const ndc = world.clone().project(camera)
      close((ndc.x + 1) / 2, corner.frame[0], `${item.name} corner ${index} across`)
      close((1 - ndc.y) / 2, corner.frame[1], `${item.name} corner ${index} down`)
    })
  }
})

const object = (overrides: Partial<SceneBlockingObjectSummary>): SceneBlockingObjectSummary => ({
  instanceId: 'i', name: 'Object', kind: 'Box', centreAcross: 0.5, centreDown: 0.5, width: 0.1, height: 0.2, cropped: [], movesDuringShot: false, ...overrides,
})
const pilot = { id: 'pilot', name: 'Pilot', category: 'Character' } as ReferenceSummary
const jacket = { id: 'jacket', name: 'Flight jacket', category: 'Wardrobe' } as ReferenceSummary

test('a person reads as its pose, its facing, its cast, and whether the frame keeps all of it', () => {
  assert.equal(describeBlockingObject(object({ kind: 'Person', pose: 'Pointing', facing: 'Three-quarter left', fullBody: true, identityMode: 'Exact character', characterReferenceId: 'pilot', wardrobeReferenceId: 'jacket' }), [pilot, jacket]),
    'Person · pointing · facing three-quarter left · Pilot, wearing Flight jacket · whole figure')
  assert.equal(describeBlockingObject(object({ kind: 'Person', pose: 'Prone', facing: 'Profile right', fullBody: false, cropped: ['bottom'] }), []),
    'Person · prone · head toward frame right · cropped · cut off at the bottom')
  assert.equal(describeBlockingObject(object({ kind: 'Person', pose: 'Neutral', facing: null, fullBody: true, identityMode: 'Exact character', characterReferenceId: 'gone' }), [pilot]),
    'Person · neutral · a character not in this project · whole figure')
  // A custom pose reads as the preset it is closest to and the limbs that moved.
  assert.equal(describeBlockingObject(object({ kind: 'Person', pose: 'Pointing', poseChanges: ['head', 'left arm'], facing: 'Front', fullBody: true }), []),
    'Person · custom pose close to pointing, head, left arm moved · facing front · whole figure')
})

test('cards, models, and objects that move or pass behind the camera say so', () => {
  assert.equal(describeBlockingObject(object({ kind: 'Card', cardRole: 'Plate' }), []), 'Image card · kept as the background plate')
  assert.equal(describeBlockingObject(object({ kind: 'Card', cardRole: 'Replace' }), []), 'Image card · replaced by its subject')
  assert.equal(describeBlockingObject(object({ kind: 'Model', cropped: ['left', 'top', 'camera'], movesDuringShot: true }), []),
    'Library model · cut off at the left and top · partly behind the camera · moves in the shot (described where it was saved)')
  // An object turning on a pivot is placed where the still's time has it.
  assert.equal(describeBlockingObject(object({ kind: 'Box', movesDuringShot: true, placedAt: 4 }), []),
    'Block · moves in the shot (placed where it is at 4.00 s)')
  assert.equal(describePlacement(object({ centreAcross: 0.504, centreDown: 0.5148, width: 0.0576, height: 0.4241 })), '50% across, 51% down, 6% × 42% of the frame')
})

const reference = (name: string, willBindVisually: boolean, detail = 'Approved image is bound to a visual reference slot.', hasApprovedImage = true): GenerationPreflightReference =>
  ({ id: name.toLowerCase(), name, category: 'Character', version: 1, hasApprovedImage, willBindVisually, detail })
const engine = (overrides: Partial<SceneBlockoutEngineSummary>): SceneBlockoutEngineSummary =>
  ({ adapterId: 'comfyui-fast-draft', name: 'ComfyUI fast draft', canDispatch: true, detail: 'Ready.', maxReferenceImages: 2, references: [], ...overrides })

test('an engine says how many reference images it gets and which go as words', () => {
  const full = 'Text canon travels; all 2 visual reference slots are already assigned.'
  const comfy = engine({ references: [reference('Painterly look', true), reference('Pilot', true), reference('Navigator', false, full), reference('Harbour', false, 'Text canon only; this approved version has no image.', false)] })
  assert.deepEqual(describeEngineLoad(comfy), {
    summary: 'ComfyUI fast draft receives the still and 2 reference images (room for 2): Painterly look, Pilot.',
    textOnly: [`Navigator: ${full}`, 'Harbour: Text canon only; this approved version has no image.'],
  })
  assert.equal(describeEngineLoad(engine({ name: 'GPT Image', maxReferenceImages: 8, references: [reference('Pilot', true)] })).summary,
    'GPT Image receives the still and 1 reference image (room for 8): Pilot.')
  assert.equal(describeEngineLoad(engine({ maxReferenceImages: 0, references: [reference('Pilot', false, 'Text canon travels; this provider route has no visual reference socket.')] })).summary,
    'ComfyUI fast draft receives the still and no reference images (room for 0); every reference goes as words.')
  assert.deepEqual(describeEngineLoad(engine({})), { summary: 'ComfyUI fast draft receives the still. This shot has no references.', textOnly: [] })
})

test('a still older than its scene says so, and a current one says nothing', () => {
  const plan = { bindingId: 'b', shotId: 's', sceneId: 'c', sceneVersion: 3, engines: [] }
  assert.equal(describeStillAge({ ...plan, currentSceneVersion: 3 }), undefined)
  assert.match(describeStillAge({ ...plan, currentSceneVersion: 5 }) ?? '', /^This still is older than the scene: it shows version 3, and the scene is now at version 5\. Rendering uses the still as it is\./)
  assert.match(describeStillAge({ ...plan, currentSceneVersion: null }) ?? '', /no longer exists/)
})

test('the engine offered first is the chosen one, else the first ready one', () => {
  const engines = [engine({ adapterId: 'comfyui-fast-draft', canDispatch: false }), engine({ adapterId: 'openai-gpt-image' }), engine({ adapterId: 'codex-imagegen' })]
  assert.equal(pickEngine(engines)?.adapterId, 'openai-gpt-image')
  assert.equal(pickEngine(engines, 'comfyui-fast-draft')?.adapterId, 'comfyui-fast-draft')
  assert.equal(pickEngine(engines, 'gone')?.adapterId, 'openai-gpt-image')
  assert.equal(pickEngine(engines.map(item => ({ ...item, canDispatch: false })))?.adapterId, 'comfyui-fast-draft')
  assert.equal(pickEngine([]), undefined)
})

test('an identical render says what became of the first, and a failed one points at Retry', () => {
  assert.equal(describeExistingRender('Prepared', 'OpenAI GPT Image'), undefined)
  assert.match(describeExistingRender('Dispatched', 'OpenAI GPT Image') ?? '', /already running with OpenAI GPT Image/)
  assert.match(describeExistingRender('Completed', 'Codex ImageGen') ?? '', /already finished with Codex ImageGen.*version stack/)
  for (const state of ['Failed', 'Cancelled'] as const) {
    const said = describeExistingRender(state, 'ComfyUI fast draft') ?? ''
    assert.match(said, /ComfyUI fast draft\. Retry it from the jobs list, or choose another engine\.$/)
    assert.doesNotMatch(said, /running|arrives/)
  }
})

test('a blockout pair fills in both ends and its brief, and a current start is the current frame', () => {
  const pair: SceneBlockoutPairSummary = {
    startCandidateId: 'start', startVersion: 4, startBindingId: 'still-a', startStillTime: 0,
    endCandidateId: 'end', endVersion: 6, endBindingId: 'still-b', endStillTime: 3.5,
    motionBrief: 'One continuous take from the start frame to the end frame. The camera pushes in.',
  }
  assert.equal(describeBlockoutPair(pair), 'Draft v4 → v6 · stills at 0.00 s and 3.50 s')
  assert.deepEqual(blockoutPairEndpoints(pair, [{ id: 'start', isCurrent: false }, { id: 'end', isCurrent: true }]),
    { firstFrameCandidateId: 'start', lastFrameCandidateId: 'end', motionBrief: pair.motionBrief })
  // Reverted to the start draft: the start picker calls it the current frame.
  assert.deepEqual(blockoutPairEndpoints(pair, [{ id: 'start', isCurrent: true }, { id: 'end', isCurrent: false }]),
    { firstFrameCandidateId: undefined, lastFrameCandidateId: 'end', motionBrief: pair.motionBrief })
  assert.equal(describeStartDraft({ candidateId: 'start', version: 4, bindingId: 'still-a', stillTime: 0, assetId: 'a', assetUrl: '/a' }),
    'Draft v4 · from the still at 0.00 s')
})
