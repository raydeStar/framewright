import { expect, test, type Locator, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

/**
 * P04 · the fallback when the compiler cannot assemble a plan, by hand.
 *
 * Opt-in: it needs a studio whose stand-in compiler leaves animation-sequence
 * out (FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE=1 for the whole e2e run, which the
 * stand-in reads). Everywhere else it is reported as skipped, never as passed.
 *
 * HALL-010 as in the main P04 journey. The panel says the compiler has no
 * animation-sequence stage and that only the span holding the contact is
 * compiled; the artist plans an idle and a reach, makes a candidate, and the
 * attempt is the reach's own clip placed from frame 27, with no hand-over
 * measurements and the old note on Use. Nothing claims an assembled clip.
 */
const fallback = !!process.env.FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE
type ProjectRow = { id: string; name: string; isActive: boolean }
type Performance = { revision: number; payload: Record<string, unknown> & { spans: Record<string, unknown>[] } }
type Attempt = { number: number; assembled: boolean; clipName: string | null; sequence: unknown; inputs: { clip: string; clipStartFrame: number } }

const fixture = (name: string) => fileURLToPath(new URL(`../../../fixtures/glb/${name}`, import.meta.url))
const headers = { 'X-Storyboard-Studio': '1' }
const evidence = process.env.P04_EVIDENCE_DIR

function ownFixture(source: string, label: string) {
  const bytes = readFileSync(source)
  const jsonLength = bytes.readUInt32LE(12)
  const document = JSON.parse(bytes.subarray(20, 20 + jsonLength).toString('utf8'))
  document.scenes[0].name = `${document.scenes[0].name} ${label}`
  let json = Buffer.from(JSON.stringify(document), 'utf8')
  if (json.length % 4 !== 0) json = Buffer.concat([json, Buffer.alloc(4 - (json.length % 4), 0x20)])
  const binary = bytes.subarray(20 + jsonLength)
  const header = Buffer.alloc(20)
  header.writeUInt32LE(0x46546c67, 0)
  header.writeUInt32LE(2, 4)
  header.writeUInt32LE(12 + 8 + json.length + binary.length, 8)
  header.writeUInt32LE(json.length, 12)
  header.writeUInt32LE(0x4e4f534a, 16)
  return Buffer.concat([header, json, binary])
}

async function importModel(page: Page, source: string, label: string) {
  const response = await page.request.post('/api/assets/models', {
    headers, multipart: { file: { name: `${label}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(source, label) } },
  })
  expect(response.ok(), await response.text()).toBe(true)
  return (await response.json()).id as string
}

let restore: (() => Promise<void>) | undefined
test.afterEach(async () => {
  const pending = restore
  restore = undefined
  await pending?.()
})

test('P04 · without animation-sequence the span that holds the contact is compiled, and the panel says so', async ({ page }, testInfo) => {
  test.skip(!fallback, 'Opt-in fallback journey: run the e2e suite with FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE=1.')
  test.setTimeout(180_000)
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error' && !/status of (409|400)/.test(message.text())) errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  const tablet = testInfo.project.name === 'tablet'
  const press = (target: Locator) => tablet ? target.tap() : target.click()
  const label = `p04-fallback-${testInfo.project.name}`
  const projectName = `P04 fallback ${testInfo.project.name}`
  const original = ((await (await page.request.get('/api/projects')).json()) as ProjectRow[]).find(project => project.isActive)!
  const created = await (await page.request.post('/api/projects', { headers, data: {
    name: projectName, production: projectName, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1280, deliveryHeight: 720,
  } })).json() as ProjectRow
  restore = async () => {
    await page.request.post(`/api/projects/${original.id}/activate`, { headers })
    const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
    for (const project of projects.filter(item => item.id === created.id || item.name === projectName))
      await page.request.delete(`/api/projects/${project.id}?acceptRatifiedLoss=true`, { headers })
  }
  await page.request.post(`/api/projects/${created.id}/activate`, { headers })

  const figure = await importModel(page, fixture('rigged-figure.glb'), `${label}-figure`)
  const clips = await importModel(page, fixture('clip-arm-raise.glb'), `${label}-clips`)
  const scene = await (await page.request.post('/api/scenes', { headers, data: { name: 'HALL-010' } })).json() as { id: string }
  const actorId = crypto.randomUUID()
  const doorId = crypto.randomUUID()
  const built = await page.request.put(`/api/scenes/${scene.id}`, { headers, data: {
    expectedVersion: 1, name: 'HALL-010',
    camera: { yaw: 0.6, pitch: 0.2, distance: 6, target: [0.2, 1, 0.2], fieldOfView: 40 },
    environment: { keyIntensity: 2.2, keyYaw: 0.8, keyPitch: 0.9, ambientIntensity: 1.4 },
    instances: [
      { id: actorId, assetId: figure, name: 'Hall actor', position: [0, 0, 0], rotation: [0, 0, 0], scale: [1, 1, 1],
        clip: { clipAssetId: clips, clipName: 'Arm raise', start: 0, end: 2, speed: 1, time: 0, loop: false, rootMotion: 'Hold', motionVersion: 2 } },
      { id: doorId, assetId: null, name: 'Door', position: [0.3, 0, 0.3], rotation: [0, 0, 0], scale: [1, 1, 1],
        placeholder: { shape: 'Box', size: [0.9, 2.0, 0.05] } },
    ],
  } })
  expect(built.ok(), await built.text()).toBe(true)
  const performanceUrl = `/api/scenes/${scene.id}/instances/${actorId}/performance`
  const projection = await (await page.request.get(performanceUrl)).json() as Performance
  const saved = await page.request.put(performanceUrl, { headers, data: {
    expectedSceneVersion: 2, expectedRevision: 0, idempotencyKey: crypto.randomUUID(),
    payload: {
      ...projection.payload, durationFrames: 120,
      spans: [{ ...projection.payload.spans[0], endFrame: 120 }],
      events: [{ id: 'grip', name: 'Grip', frame: 42 }, { id: 'knock', name: 'Knock', frame: 48 }, { id: 'release', name: 'Release', frame: 60 }, { id: 'plant', name: 'Rear foot plant', frame: 82 }],
      contacts: [{ id: 'handle', effector: 'LeftHand', propInstanceId: doorId, propAssetId: null, localTarget: [0, 1, 0], startFrame: 42, endFrame: 60, toleranceMm: 10 }],
      rationale: 'The knock stops the reach.',
    },
  } })
  expect(saved.ok(), await saved.text()).toBe(true)

  const panel = page.getByTestId('motion-candidates')
  await page.goto('/')
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const picker = page.getByLabel('Open scene')
  if (await picker.isVisible()) await picker.selectOption(scene.id)
  await press(page.getByTestId('scene-objects').getByRole('button', { name: /^Hall actor/ }))
  await panel.scrollIntoViewIfNeeded()
  await press(panel.getByTestId('motion-candidates-summary'))

  // It says so, before anything is made.
  await expect(panel.getByTestId('motion-compiler-status')).toHaveAttribute('data-assembles', 'false')
  await expect(panel.getByTestId('motion-compiler-status')).not.toContainText('assembling')
  await expect(panel.getByTestId('motion-assembly-note')).toContainText('This compiler has no animation-sequence stage, so it cannot assemble the whole plan.')
  await expect(panel.getByTestId('motion-assembly-note')).toContainText('one clip per attempt')
  // The first plan it offers is the reach alone, as before.
  await expect(panel.getByTestId('motion-span-1')).toHaveCount(0)
  await expect(panel.getByTestId('motion-span-action-0')).toHaveValue('reach')

  await panel.getByTestId('motion-span-action-0').selectOption('idle')
  await panel.getByTestId('motion-span-start-0').fill('0')
  await panel.getByTestId('motion-span-end-0').fill('30')
  await press(panel.getByTestId('motion-add-span'))
  await panel.getByTestId('motion-span-action-1').selectOption('reach')
  await panel.getByTestId('motion-span-start-1').fill('27')
  await panel.getByTestId('motion-span-end-1').fill('75')
  await press(panel.getByTestId('motion-check'))
  const verdict = panel.getByTestId('motion-verdict')
  await expect(verdict).toHaveAttribute('data-ok', 'true')
  await expect(verdict).not.toContainText('holds the plan\'s last pose')
  await press(panel.getByTestId('motion-make'))

  const first = panel.getByTestId('motion-attempt-1')
  await expect(first).toHaveAttribute('data-state', 'Completed', { timeout: 60_000 })
  await expect(first.getByTestId('motion-candidate')).toContainText('0.039 mm')
  await expect(first.getByTestId('motion-attempt-inputs')).toContainText('Arm raise from frame 27 · the span that holds the contact')
  await expect(first.getByTestId('motion-attempt-inputs')).toHaveAttribute('data-assembled', 'false')
  await expect(first.getByTestId('motion-checks')).toContainText('Rear foot plant: frame 82 · Outside the compiled span')
  // No hand-over measurements are shown for a clip that was not assembled.
  await expect(first.getByTestId('motion-sequence')).toHaveCount(0)
  const made = ((await (await page.request.get(`/api/scenes/${scene.id}/instances/${actorId}/motion-candidates`)).json()) as Attempt[])[0]
  expect([made.assembled, made.clipName, made.inputs.clip, made.inputs.clipStartFrame, made.sequence]).toEqual([false, 'Arm raise', 'Arm raise', 27, null])

  await first.getByTestId('motion-note').fill('Fallback check.')
  await press(first.getByTestId('motion-approve'))
  await expect(first.getByTestId('motion-use-note')).toContainText('this build does not offset a clip, so check the timing')
  if (evidence) await first.screenshot({ path: `${evidence}/p04-fallback-${testInfo.project.name}-panel.png` })
  expect(errors, `Browser errors: ${errors.join('\n')}`).toEqual([])
})
