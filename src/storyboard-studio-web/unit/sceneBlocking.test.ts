import { test } from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { Box3, Euler, MeshBasicMaterial, Object3D, PerspectiveCamera, Vector3 } from 'three'
import { buildMannequin } from '../src/components/sceneMannequin.ts'
import { PERSON_POSES } from '../src/scenePoses.ts'
import { orbitCameraPosition } from '../src/sceneFraming.ts'
import { describeBlockingObject, describePlacement } from '../src/sceneBlocking.ts'
import type { ReferenceSummary, SceneBlockingObjectSummary } from '../src/types.ts'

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
})

test('cards, models, and objects that move or pass behind the camera say so', () => {
  assert.equal(describeBlockingObject(object({ kind: 'Card', cardRole: 'Plate' }), []), 'Image card · kept as the background plate')
  assert.equal(describeBlockingObject(object({ kind: 'Card', cardRole: 'Replace' }), []), 'Image card · replaced by its subject')
  assert.equal(describeBlockingObject(object({ kind: 'Model', cropped: ['left', 'top', 'camera'], movesDuringShot: true }), []),
    'Library model · cut off at the left and top · partly behind the camera · moves in the shot (described where it was saved)')
  assert.equal(describePlacement(object({ centreAcross: 0.504, centreDown: 0.5148, width: 0.0576, height: 0.4241 })), '50% across, 51% down, 6% × 42% of the frame')
})
