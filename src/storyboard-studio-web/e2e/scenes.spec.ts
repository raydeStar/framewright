import { expect, test, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

const block = fileURLToPath(new URL('../../../fixtures/glb/asymmetric-block.glb', import.meta.url))
const figure = fileURLToPath(new URL('../../../fixtures/glb/rigged-figure.glb', import.meta.url))
const clip = fileURLToPath(new URL('../../../fixtures/glb/clip-arm-raise.glb', import.meta.url))

test('local lighting controls persist and draw after reopening', async ({ page }) => {
  const verifyConsole = failOnConsoleErrors(page)
  await page.goto('/')
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const createdResponse = page.waitForResponse(response => response.url().endsWith('/api/scenes') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'New scene' }).click()
  const created = await (await createdResponse).json()
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(created.name)
  await page.getByText('Color and local lights', { exact: true }).click()
  await page.getByLabel('Filmic light response').check()
  await page.getByLabel('Show floor grid').uncheck()
  await page.getByRole('button', { name: 'Add local light', exact: true }).click()
  await page.getByLabel('Local light 1 brightness').fill('75')
  await page.getByLabel('Local light 1 X', { exact: true }).fill('2.5')
  await page.getByLabel('Cast shadows', { exact: true }).check()
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByText('Color and local lights', { exact: true }).click()
  await expect(page.getByLabel('Local light 1 brightness')).toHaveValue('75')
  await expect(page.getByLabel('Local light 1 X', { exact: true })).toHaveValue('2.5')
  await expect(page.getByLabel('Filmic light response')).toBeChecked()
  await expect(page.getByLabel('Show floor grid')).not.toBeChecked()
  await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')
  verifyConsole()
})

function failOnConsoleErrors(page: Page, allowed: RegExp[] = []) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
}

/** A per-run copy of the fixture, so each browser project owns its own model. */
function ownFixture(source: string, label: string) {
  const bytes = readFileSync(source)
  const jsonLength = bytes.readUInt32LE(12)
  const document = JSON.parse(bytes.subarray(20, 20 + jsonLength).toString('utf8'))
  document.scenes[0].name = `${document.scenes[0].name} scene-${label}`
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

test('edits made while saving remain in the working scene', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const createdResponse = page.waitForResponse(response =>
    response.url().endsWith('/api/scenes') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'New scene' }).click()
  const created = await (await createdResponse).json() as { name: string }
  // Version 1 may already be visible for the previously selected scene. Wait
  // for the POST result to reach the form before editing the new scene.
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(created.name)
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByLabel('Scene name', { exact: true }).fill('Saved name')
  let release!: () => void
  let received!: () => void
  const held = new Promise<void>(resolve => { release = resolve })
  const ready = new Promise<void>(resolve => { received = resolve })
  await page.route('**/api/scenes/*', async route => {
    if (route.request().method() !== 'PUT') { await route.continue(); return }
    const response = await route.fetch()
    received()
    await held
    await route.fulfill({ response })
  })
  await page.getByTestId('scene-save').click()
  await ready
  await page.getByLabel('Scene name', { exact: true }).fill('Newer working name')
  release()
  await expect(page.getByTestId('scene-save')).toBeEnabled()
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue('Newer working name')
  await page.unroute('**/api/scenes/*')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 3')
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue('Newer working name')
})

test('a long scene name keeps the stage and Save on screen, and the stage holds its size as it saves', async ({ page }, testInfo) => {
  await page.goto('/')
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const createdResponse = page.waitForResponse(response =>
    response.url().endsWith('/api/scenes') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'New scene' }).click()
  const created = await (await createdResponse).json() as { name: string }
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(created.name)
  // The list of scenes to open is as wide as its longest name. On an iPad a
  // long one pushed the header, and the whole scene with it, past the screen;
  // the stage then changed size each time Save changed its label.
  await page.getByLabel('Scene name', { exact: true }).fill(`The tavern corner where the long working name lives, ${testInfo.project.name}`)
  const save = page.getByTestId('scene-save')
  await save.click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2 · saved')

  const stage = page.getByTestId('scene-stage')
  const stageWidthOnScreen = async (when: string) => {
    const screen = page.viewportSize()!.width
    const [stageBox, saveBox] = [(await stage.boundingBox())!, (await save.boundingBox())!]
    expect(stageBox.x + stageBox.width, `${when}: the stage ends on screen`).toBeLessThanOrEqual(screen)
    expect(saveBox.x + saveBox.width, `${when}: Save is on screen`).toBeLessThanOrEqual(screen)
    return stageBox.width
  }
  const saved = await stageWidthOnScreen('saved')
  await page.getByRole('button', { name: 'Add box stand-in' }).click()
  await expect(save).toContainText('Save scene')
  expect(await stageWidthOnScreen('unsaved'), 'the stage with unsaved changes').toBe(saved)

  let release!: () => void
  const held = new Promise<void>(resolve => { release = resolve })
  await page.route('**/api/scenes/*', async route => {
    if (route.request().method() === 'PUT') await held
    await route.continue()
  })
  await save.click()
  await expect(save).toContainText('Saving')
  expect(await stageWidthOnScreen('saving'), 'the stage while saving').toBe(saved)
  release()
  await expect(page.getByTestId('scene-version')).toContainText('Version 3 · saved')
  await page.unroute('**/api/scenes/*')
})

test('removing an object while its model loads does not bring it back', async ({ page }, testInfo) => {
  const name = `delayed-model-${testInfo.project.name}`
  await page.goto('/')
  const imported = await page.request.post('/api/assets/models', {
    headers: { 'X-Storyboard-Studio': '1' },
    multipart: { file: { name: `${name}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, name) } },
  })
  expect(imported.ok()).toBe(true)
  const asset = await imported.json()
  let release!: () => void
  let requested!: () => void
  const held = new Promise<void>(resolve => { release = resolve })
  const started = new Promise<void>(resolve => { requested = resolve })
  await page.route(`**/api/assets/${asset.id}/content`, async route => {
    const response = await route.fetch()
    requested()
    await held
    await route.fulfill({ response })
  })
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await page.getByLabel('Add model to scene').selectOption({ label: name })
  await started
  await page.getByRole('button', { name: 'Remove from scene', exact: true }).click()
  await expect(page.getByTestId('scene-stage')).toHaveAttribute('data-objects', '0')
  const delivered = page.waitForResponse(`**/api/assets/${asset.id}/content`)
  release()
  await delivered
  // Let decoding and the loader callback finish before checking the graph.
  await page.waitForTimeout(700)
  await expect(page.getByTestId('scene-stage')).toHaveAttribute('data-objects', '0')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('saved')
})

test('two instances of one model are placed, moved independently, and reopen after a reload', async ({ page }, testInfo) => {
  // Switching or removing objects remounts loaders, and an aborted model fetch
  // is reported by WebKit as a failed load. The viewport falls back to a
  // placeholder rather than showing the artist an error.
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const modelName = `scene-block-${label}`

  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('input[type="file"]').setInputFiles({
    name: `${modelName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, label),
  })
  await expect(page.getByText('1 asset imported into the library.')).toBeVisible()

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByTestId('scene-workspace')).toBeVisible()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')

  // Place the same model twice.
  const objects = page.getByTestId('scene-objects')
  await objects.getByLabel('Add model to scene').selectOption({ label: modelName })
  // Wait for the first object to land: the picker resets to its empty option
  // between picks, and picking again before it has would be one pick, not two.
  await expect(objects.getByRole('button', { name: new RegExp(modelName) })).toHaveCount(1)
  await objects.getByLabel('Add model to scene').selectOption({ label: modelName })
  await expect(objects.getByRole('button', { name: new RegExp(modelName) })).toHaveCount(2)

  // Move the second one only.
  const placement = page.getByTestId('scene-placement')
  await placement.getByLabel('Object name').fill('Right block')
  await placement.getByLabel('position X').fill('2.5')
  await placement.getByLabel('position Z').fill('1')
  await placement.getByLabel('scale X').fill('2')
  await placement.getByLabel('rotation Y').fill('0.8')

  // Scene Director Mode is the same working scene in full view. Unsaved edits
  // and the selected object survive entering and leaving it.
  await page.getByRole('button', { name: 'Director Mode' }).click()
  await expect(page.getByTestId('scene-workspace')).toHaveClass(/director-mode/)
  await page.getByRole('button', { name: 'Exit Director' }).click()
  await expect(placement.getByLabel('position X')).toHaveValue('2.5')
  await expect(placement.getByLabel('rotation Y')).toHaveValue('0.8')

  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')
  await expect(page.getByTestId('scene-version')).toContainText('saved')

  // Reopening shows both objects with their own transforms, and one model
  // revision behind both of them.
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  // The lazy viewport replaces a short loading placeholder above the tablet
  // inspector. Wait for that layout before aiming a pointer at an object.
  await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')
  await expect(page.getByTestId('scene-stage')).toHaveAttribute('data-objects', '2')
  const rightBlock = page.getByTestId('scene-objects').getByRole('button', { name: /Right block/ })
  if (testInfo.project.name === 'tablet') await rightBlock.tap()
  else await rightBlock.click()
  await expect(rightBlock).toHaveAttribute('aria-pressed', 'true')
  const reopened = page.getByTestId('scene-placement')
  await expect(reopened.getByLabel('position X')).toHaveValue('2.5')
  await expect(reopened.getByLabel('scale X')).toHaveValue('2')

  const scenes = await (await page.request.get('/api/scenes')).json()
  const scene = await (await page.request.get(`/api/scenes/${scenes[0].id}`)).json()
  expect(scene.instances).toHaveLength(2)
  expect(scene.instances[0].assetId).toBe(scene.instances[1].assetId)
  expect(scene.instances[0].position).not.toEqual(scene.instances[1].position)
  expect(scene.camera.distance).toBeGreaterThan(0)
  await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')

  // Both instances must really reach the scene graph, not just the API: an
  // object that never drew would otherwise pass every assertion above.
  await expect(page.getByTestId('scene-stage')).toHaveAttribute('data-objects', '2')
  await expect(page.getByTestId('scene-object-count')).toContainText('2 objects')
  await page.screenshot({ path: testInfo.outputPath('scene-qc.png'), fullPage: true })

  // Framing pulls an object parked away from the origin back into view.
  await page.getByRole('button', { name: 'Frame all' }).click()
  const framed = await (await page.request.get(`/api/scenes/${scenes[0].id}`)).json()
  expect(framed.instances).toHaveLength(2)
  verifyConsole()
})

test('a saved scene renders a delivery-sized still into the ordinary review path', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const modelName = `scene-still-${label}`

  await page.goto('/')
  const before = await (await page.request.get('/api/studio')).json()
  const targetShot = before.shots[0]
  const delivery = before.project

  const imported = await page.request.post('/api/assets/models', {
    headers: { 'X-Storyboard-Studio': '1' },
    multipart: { file: { name: `${modelName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, `still-${label}`) } },
  })
  expect(imported.ok()).toBe(true)

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByTestId('scene-objects').getByLabel('Add model to scene').selectOption({ label: modelName })
  await page.getByTestId('scene-placement').getByLabel('position X').fill('1.25')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')
  await expect(page.getByTestId('scene-stage')).toHaveAttribute('data-objects', '1')

  const shotSetup = page.getByTestId('scene-shot')
  await shotSetup.getByLabel('Scene shot').selectOption(targetShot.id)
  await shotSetup.getByLabel('Shot camera yaw').fill('0.9')
  await shotSetup.getByLabel('Shot still time').fill('0.5')
  const render = shotSetup.getByRole('button', { name: 'Render still for review' })
  await expect(render).toBeEnabled()
  await render.click()

  await expect(page.getByTestId('review-workspace')).toBeVisible()
  await expect(page.getByText(new RegExp(`${targetShot.code} v${targetShot.version + 1} is ready in Review`))).toBeVisible()

  const scenes = await (await page.request.get('/api/scenes')).json()
  const scene = scenes.find((item: { name: string }) => item.name === 'Untitled scene') ?? scenes[0]
  const bindingsResponse = await page.request.get(`/api/scenes/${scene.id}/shot-stills`)
  expect(bindingsResponse.ok()).toBe(true)
  const bindings = await bindingsResponse.json()
  const binding = bindings.find((item: { shotId: string }) => item.shotId === targetShot.id)
  expect(binding).toBeTruthy()
  expect(binding.sceneVersion).toBe(2)
  expect(binding.shotVersion).toBe(targetShot.version + 1)
  expect(binding.camera.yaw).toBeCloseTo(0.9, 5)
  expect(binding.stillTime).toBeCloseTo(0.5, 5)
  expect(binding.deliveryWidth).toBe(delivery.deliveryWidth)
  expect(binding.deliveryHeight).toBe(delivery.deliveryHeight)
  expect(binding.snapshotHash).toMatch(/^[0-9a-f]{64}$/)

  const imageResponse = await page.request.get(binding.stillAssetUrl)
  expect(imageResponse.ok()).toBe(true)
  const png = await imageResponse.body()
  expect(png.subarray(0, 8)).toEqual(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]))
  expect(png.readUInt32BE(16)).toBe(delivery.deliveryWidth)
  expect(png.readUInt32BE(20)).toBe(delivery.deliveryHeight)

  const after = await (await page.request.get('/api/studio')).json()
  const reviewed = after.shots.find((item: { id: string }) => item.id === targetShot.id)
  expect(reviewed.version).toBe(targetShot.version + 1)
  expect(reviewed.currentAssetId).toBe(binding.stillAssetId)
  const candidates = await (await page.request.get(`/api/shots/${targetShot.id}/candidates`)).json()
  expect(candidates.find((item: { isCurrent: boolean }) => item.isCurrent).assetId).toBe(binding.stillAssetId)

  const ratified = await page.request.post(`/api/shots/${targetShot.id}/ratify`, {
    data: { expectedVersion: reviewed.version, reason: 'Approved scene still for exact-frame browser proof.' },
  })
  expect(ratified.ok()).toBeTruthy()
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByTestId('scene-shot').getByAltText(`${targetShot.code} scene still`)).toBeVisible()
  await page.screenshot({ path: testInfo.outputPath('scene-shot-still.png'), fullPage: true })

  // The animated action remains an explicit artist click. The browser draws
  // exact scene times to PNG; the service owns resumable storage and encoding.
  const renderJobId = crypto.randomUUID()
  const renderManifestId = crypto.randomUUID()
  const renderSummary = {
    jobId: renderJobId, manifestId: renderManifestId, bindingId: binding.id,
    sceneId: scene.id, shotId: targetShot.id, shotCode: targetShot.code, sourceShotVersion: reviewed.version,
    state: 'Running', progress: 0, phase: 'Waiting for exact scene frames', error: null,
    width: delivery.deliveryWidth, height: delivery.deliveryHeight,
    framesPerSecond: delivery.framesPerSecond, frameCount: 2,
    startTime: 0, endTime: 2 / delivery.framesPerSecond,
    startCamera: { yaw: 0.1, pitch: 0.35, distance: 8, target: [0, 0.8, 0], fieldOfView: 42 },
    endCamera: binding.camera,
    missingFrames: [0, 1], encoder: 'browser-proof-ffmpeg', manifestHash: 'a'.repeat(64),
    attempt: 1, retryOfJobId: null, outputAssetId: null, outputAssetUrl: null, promoted: false,
  }
  const uploadedFrames: Buffer[] = []
  await page.route(`**/api/scenes/${scene.id}/shot-renders`, route => route.fulfill({
    status: 200, contentType: 'application/json', body: JSON.stringify(renderSummary),
  }))
  await page.route('**/api/scene-renders/**', route => {
    const request = route.request()
    const path = new URL(request.url()).pathname
    const frame = path.match(/\/frames\/(\d+)$/)
    if (request.method() === 'POST' && frame) {
      uploadedFrames.push(request.postDataBuffer() ?? Buffer.alloc(0))
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({
        jobId: renderJobId, frameIndex: Number(frame[1]), contentHash: String(frame[1]).padStart(64, '0'),
        alreadyPresent: false, uploadedFrames: uploadedFrames.length, frameCount: 2,
      }) })
    }
    if (request.method() === 'POST' && path.endsWith('/complete')) {
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({
        ...renderSummary, state: 'Completed', progress: 100, phase: 'Animated take ready for review',
        missingFrames: [], outputAssetId: crypto.randomUUID(), outputAssetUrl: '/api/assets/proof/content', promoted: true,
      }) })
    }
    return route.continue()
  })

  const take = page.getByTestId('scene-render-take')
  await expect(take).toBeEnabled()
  await take.click()
  await expect(page.getByText(`${targetShot.code} has an exact-frame animated take ready in Shot review.`)).toBeVisible()
  expect(uploadedFrames).toHaveLength(2)
  const pngSignature = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10])
  // Chromium exposes the PNG bytes inside the multipart body. WebKit exposes a
  // non-empty FormData representation but not its binary payload byte-for-byte;
  // its real delivery PNG is already proven above through this same capture.
  expect(uploadedFrames.every(frame => frame.length > 0)).toBeTruthy()
  if (testInfo.project.name === 'desktop')
    expect(uploadedFrames.every(frame => frame.indexOf(pngSignature) >= 0)).toBeTruthy()
  verifyConsole()
})

test('removing an object leaves the model in the library and a stale save is refused', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/, /409 \(Conflict\)/])
  const label = testInfo.project.name
  const modelName = `scene-removal-${label}`

  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('input[type="file"]').setInputFiles({
    name: `${modelName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, `removal-${label}`),
  })
  await expect(page.getByText('1 asset imported into the library.')).toBeVisible()

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  // Wait for the new scene to be the open one; adding a model before that
  // would edit the scene being replaced.
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByTestId('scene-objects').getByLabel('Add model to scene').selectOption({ label: modelName })
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')

  const scenes = await (await page.request.get('/api/scenes')).json()
  const sceneId = scenes[0].id as string

  // Someone else saves the same scene while this view is open.
  const current = await (await page.request.get(`/api/scenes/${sceneId}`)).json()
  const elsewhere = await page.request.put(`/api/scenes/${sceneId}`, {
    data: { ...current, expectedVersion: current.version, instances: [] },
  })
  expect(elsewhere.ok()).toBe(true)

  // This view's save is refused rather than erasing that newer work.
  await page.getByTestId('scene-placement').getByLabel('position X').fill('3')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-error')).toContainText(/now version/i)
  const afterConflict = await (await page.request.get(`/api/scenes/${sceneId}`)).json()
  expect(afterConflict.instances).toHaveLength(0)

  // The model itself is untouched by any of this.
  const assets = await (await page.request.get('/api/assets')).json()
  const model = assets.find((asset: { kind: string; displayName: string }) => asset.kind === 'Model' && asset.displayName === modelName)
  expect(model).toBeTruthy()
  expect(model.isArchived).toBe(false)
  const profile = await page.request.get(`/api/assets/${model.id}/model-profile`)
  expect(profile.ok()).toBe(true)
  verifyConsole()
})

test('an agent directs one of two identical props and leaves the other alone', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const modelName = `scene-direct-${label}`

  // A WebMCP-capable browser, simulated by the same shim the other agent
  // journeys use. This proves the contract, not native host support.
  await page.addInitScript(() => {
    const tools = new Map<string, unknown>()
    Object.defineProperty(window, '__framewrightTools', { value: tools })
    Object.defineProperty(document, 'modelContext', { configurable: true, value: {
      registerTool(tool: { name: string }, options: { signal: AbortSignal }) {
        tools.set(tool.name, tool)
        options.signal.addEventListener('abort', () => tools.delete(tool.name), { once: true })
      },
    } })
  })

  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('input[type="file"]').setInputFiles({
    name: `${modelName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, `direct-${label}`),
  })
  await expect(page.getByText('1 asset imported into the library.')).toBeVisible()

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')

  // Two instances of one model.
  const objects = page.getByTestId('scene-objects')
  await objects.getByLabel('Add model to scene').selectOption({ label: modelName })
  await page.getByTestId('scene-placement').getByLabel('Object name').fill('Left prop')
  await page.getByTestId('scene-placement').getByLabel('position X').fill('-3')
  await objects.getByLabel('Add model to scene').selectOption({ label: modelName })
  await page.getByTestId('scene-placement').getByLabel('Object name').fill('Right prop')
  await page.getByTestId('scene-placement').getByLabel('position X').fill('3')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')

  // Select the left prop, so that is what the agent is looking at.
  await objects.getByRole('button', { name: /Left prop/ }).click()
  await expect(page.getByTestId('scene-placement').getByLabel('Object name')).toHaveValue('Left prop')

  type Envelope = { ok: boolean; code: string; data?: { stateToken?: string; selectedObject?: { instanceId: string; name: string }; scene?: { version: number }; objects?: unknown[]; view?: { time: number } } }
  const call = (name: string, input: object) => page.evaluate(({ name, input }) => {
    const tools = (window as unknown as { __framewrightTools: Map<string, { execute: (input: object, context: object) => Promise<unknown> }> }).__framewrightTools
    return tools.get(name)!.execute(input, {}) as Promise<unknown>
  }, { name, input }) as Promise<Envelope>

  await expect.poll(async () => (await call('get_director_context', {})).code).toBe('scene_director_context')
  const context = await call('get_director_context', {})
  expect(context.data!.selectedObject!.name).toBe('Left prop')
  expect(context.data!.objects).toHaveLength(2)
  expect(context.data!.view!.time).toBe(0)

  // The live browser must never answer with the older saved transform while
  // the artist has a different draft on screen. Save restores a context the
  // service can bind and validate.
  await page.getByTestId('scene-placement').getByLabel('position X').fill('-2.5')
  expect((await call('get_director_context', {})).code).toBe('unsaved_scene')
  expect((await call('propose_scene_edit', {
    instanceId: context.data!.selectedObject!.instanceId,
    expectedSceneVersion: context.data!.scene!.version,
    observedStateToken: context.data!.stateToken,
    direction: 'This must not be staged against an unsaved draft.', rationale: '',
    position: [-2.5, 0, 0], idempotencyKey: `unsaved-${Date.now()}-${Math.random()}`,
  })).code).toBe('unsaved_scene')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 3')

  const savedContext = await call('get_director_context', {})
  expect(savedContext.code).toBe('scene_director_context')

  // The visible clock is context too. A proposal read at one frame cannot be
  // smuggled onto another frame merely because the saved scene is unchanged.
  await page.getByLabel('Playback time').fill('0.5')
  await expect(page.getByTestId('scene-playhead')).toContainText('0.50 s')
  expect((await call('propose_scene_edit', {
    instanceId: savedContext.data!.selectedObject!.instanceId,
    expectedSceneVersion: savedContext.data!.scene!.version,
    observedStateToken: savedContext.data!.stateToken,
    direction: 'This must not be staged against another frame.', rationale: '',
    rotation: [0, 1.2, 0], idempotencyKey: `wrong-time-${Date.now()}-${Math.random()}`,
  })).code).toBe('stale_context')
  await page.getByLabel('Playback time').fill('0')
  await expect(page.getByTestId('scene-playhead')).toContainText('0.00 s')
  const resetContext = await call('get_director_context', {})

  const proposal = await call('propose_scene_edit', {
    instanceId: resetContext.data!.selectedObject!.instanceId,
    expectedSceneVersion: resetContext.data!.scene!.version,
    observedStateToken: resetContext.data!.stateToken,
    direction: 'Turn the left prop to face the gate.',
    rationale: 'It reads as facing away from camera.',
    rotation: [0, 1.2, 0],
    idempotencyKey: `scene-${Date.now()}-${Math.random()}`,
  })
  expect(proposal.ok).toBe(true)

  // Staging changed nothing: the scene is still at the saved version.
  await expect(page.getByTestId('scene-version')).toContainText('Version 3')

  const staged = page.getByTestId('scene-proposals')
  await expect(staged.getByTestId('scene-proposal').first()).toContainText('Left prop')
  await staged.getByRole('button', { name: 'Apply to this object' }).first().click()

  // Applying puts the change in working state for that one object; saving is
  // still the artist's move.
  await expect(page.getByTestId('scene-placement').getByLabel('rotation Y')).toHaveValue('1.2')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 4')

  const scenes = await (await page.request.get('/api/scenes')).json()
  const scene = await (await page.request.get(`/api/scenes/${scenes[0].id}`)).json()
  const left = scene.instances.find((instance: { name: string }) => instance.name === 'Left prop')
  const right = scene.instances.find((instance: { name: string }) => instance.name === 'Right prop')
  expect(left.rotation[1]).toBeCloseTo(1.2, 4)
  expect(left.position[0]).toBeCloseTo(-2.5, 4)
  // The identical prop beside it never moved.
  expect(right.rotation[1]).toBe(0)
  expect(right.position[0]).toBe(3)
  verifyConsole()
})

test('the scene stays fully usable without any browser agent', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const modelName = `scene-manual-${label}`

  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('input[type="file"]').setInputFiles({
    name: `${modelName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, `manual-${label}`),
  })
  await expect(page.getByText('1 asset imported into the library.')).toBeVisible()

  // No WebMCP in this browser at all.
  expect(await page.evaluate(() => 'modelContext' in document)).toBe(false)

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByTestId('scene-objects').getByLabel('Add model to scene').selectOption({ label: modelName })
  await page.getByTestId('scene-placement').getByLabel('position Y').fill('1.5')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')
  await expect(page.getByTestId('scene-proposals')).toContainText('No proposals yet')
  verifyConsole()
})

/**
 * A reference picture nobody else in this run is reading from. The asset store
 * is content addressed, so identical bytes anywhere else in the suite would be
 * the same asset; the label makes these bytes this journey's own.
 */
function ownReference(label: string) {
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=', 'base64')
  return Buffer.concat([png, Buffer.from(`scene-blockout-reference-${label}`, 'utf8')])
}

/** The shim the other agent journeys use. It proves the contract, not native host support. */
async function withWebMcp(page: Page) {
  await page.addInitScript(() => {
    const tools = new Map<string, unknown>()
    Object.defineProperty(window, '__framewrightTools', { value: tools })
    Object.defineProperty(document, 'modelContext', { configurable: true, value: {
      registerTool(tool: { name: string }, options: { signal: AbortSignal }) {
        tools.set(tool.name, tool)
        options.signal.addEventListener('abort', () => tools.delete(tool.name), { once: true })
      },
    } })
  })
}

type Envelope = { ok: boolean; code: string; message: string; data?: Record<string, unknown> }

const callTool = (page: Page, name: string, input: object) => page.evaluate(({ name, input }) => {
  const tools = (window as unknown as { __framewrightTools: Map<string, { execute: (input: object, context: object) => Promise<unknown> }> }).__framewrightTools
  return tools.get(name)!.execute(input, {}) as Promise<unknown>
}, { name, input }) as Promise<Envelope>

test('an agent reads a reference into a plan and the artist builds and corrects the blockout', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const modelName = `blockout-chair-${label}`
  const referenceName = `chain-court-${label}`

  await withWebMcp(page)
  await page.goto('/')

  const upload = await page.request.post('/api/assets/images', {
    headers: { 'X-Storyboard-Studio': '1' },
    multipart: { file: { name: `${referenceName}.png`, mimeType: 'image/png', buffer: ownReference(label) } },
  })
  expect(upload.ok()).toBeTruthy()

  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('input[type="file"]').setInputFiles({
    name: `${modelName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, `blockout-${label}`),
  })
  await expect(page.getByText('1 asset imported into the library.')).toBeVisible()
  const models = await (await page.request.get('/api/assets')).json()
  const modelId = models.find((asset: { displayName: string }) => asset.displayName === modelName).id

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')

  // The artist chooses which reference is being read from. Until then the agent
  // has nothing to propose against.
  await expect.poll(async () => (await callTool(page, 'propose_scene_blockout', {
    observedReferenceHash: 'nothing', title: 'Premature', summary: 'No reference is selected.',
    items: [{ role: 'Figure', shape: 'Box', size: [1, 1, 1] }], idempotencyKey: `early-${label}`,
  })).code).toBe('no_reference_selected')

  await page.getByTestId('scene-reference').getByLabel('Scene reference').selectOption({ label: referenceName })

  const context = await callTool(page, 'get_director_context', {})
  const reference = context.data!.reference as { assetId: string; name: string; contentHash: string }
  expect(reference.name).toBe(referenceName)

  const proposed = await callTool(page, 'propose_scene_blockout', {
    observedReferenceHash: reference.contentHash,
    title: `Chain court ${label}`,
    summary: 'A seat the library already has, a standing figure, and the floor.',
    camera: { yaw: 1.1, pitch: 0.4, distance: 8, target: [0, 1, 0], fieldOfView: 35 },
    assumptions: ['The floor is flat.'],
    uncertainties: ['The right third of the reference is behind the chain.'],
    items: [
      { role: 'Magistrate chair', matchAssetId: modelId, position: [0, 0, -1.5], confidence: 'Certain', note: 'Matches the block in the library.' },
      { role: 'Standing figure', shape: 'Cylinder', size: [0.5, 1.8, 0.5], position: [1.2, 0.9, 0], confidence: 'Approximate', motionIntent: 'Walks toward the chair.' },
      { role: 'Court floor', shape: 'Plane', size: [12, 0.1, 12], confidence: 'Occluded', note: 'Far edge is not visible.' },
    ],
    idempotencyKey: `blockout-${label}-${Date.now()}`,
  })
  expect(proposed.ok).toBeTruthy()

  // Proposing built nothing: the open scene is still empty and still version 1.
  await expect(page.getByTestId('scene-object-count')).toContainText('0 objects')
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')

  const staged = page.getByTestId('scene-blockouts')
  await expect(staged.getByTestId('scene-blockout').first()).toContainText('Standing figure')
  // What the plan could not see is on screen with the plan, not buried.
  await expect(staged.getByTestId('scene-blockout-uncertainty').first()).toContainText('behind the chain')

  await staged.getByRole('button', { name: 'Build blockout scene' }).first().click()
  await expect(page.getByTestId('scene-object-count')).toContainText('3 objects')

  // Three distinct objects: one real model and two different stand-ins.
  const stage = page.getByTestId('scene-stage')
  await expect.poll(async () => stage.evaluate(node => node.dataset.blockouts)).toBe('2')
  const objects = page.getByTestId('scene-objects')
  await expect(objects.getByRole('button', { name: /Standing figure/ })).toContainText('Cylinder stand-in')
  await expect(objects.getByRole('button', { name: /Magistrate chair/ })).toContainText(modelName)

  // The artist corrects one placement and the framing, independently.
  await objects.getByRole('button', { name: /Magistrate chair/ }).click()
  await page.getByTestId('scene-placement').getByLabel('position X').fill('2.75')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')

  // Reopen the studio from cold: the correction, the stand-ins, and where this
  // scene came from all survive.
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByTestId('scene-object-count')).toContainText('3 objects')
  await expect(page.getByTestId('scene-built-from')).toContainText(referenceName)

  const scenes = await (await page.request.get('/api/scenes')).json()
  const built = scenes.find((item: { name: string }) => item.name === `Chain court ${label}`)
  const scene = await (await page.request.get(`/api/scenes/${built.id}`)).json()
  const chair = scene.instances.find((instance: { name: string }) => instance.name === 'Magistrate chair')
  const figure = scene.instances.find((instance: { name: string }) => instance.name === 'Standing figure')
  const floor = scene.instances.find((instance: { name: string }) => instance.name === 'Court floor')
  expect(chair.position[0]).toBeCloseTo(2.75, 4)
  expect(chair.assetId).toBe(modelId)
  // The stand-in beside it kept its own geometry and never moved.
  expect(figure.placeholder.shape).toBe('Cylinder')
  expect(figure.position).toEqual([1.2, 0.9, 0])

  // Replace exactly that stand-in with a reusable library revision. The
  // existing instance remains the target: placement, the rest of the scene,
  // lighting, camera, and plan lineage do not move with the payload swap.
  await objects.getByRole('button', { name: /Standing figure/ }).click()
  const replacement = page.getByTestId('scene-replacement')
  await replacement.getByLabel('Replacement model').selectOption(modelId)
  await replacement.getByRole('button', { name: 'Replace this object' }).click()
  await expect(page.getByTestId('scene-placement')).toContainText(`${modelName} · revision 1`)
  const replacementSave = page.waitForResponse(response => response.request().method() === 'PUT'
    && new URL(response.url()).pathname === `/api/scenes/${built.id}`
    && response.ok())
  await page.getByTestId('scene-save').click()
  await replacementSave
  await expect(page.getByTestId('scene-version')).toContainText('saved')

  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const replacedScene = await (await page.request.get(`/api/scenes/${built.id}`)).json()
  const replaced = replacedScene.instances.find((instance: { name: string }) => instance.name === 'Standing figure')
  const chairAfter = replacedScene.instances.find((instance: { name: string }) => instance.name === 'Magistrate chair')
  const floorAfter = replacedScene.instances.find((instance: { name: string }) => instance.name === 'Court floor')
  expect(replaced.id).toBe(figure.id)
  expect(replaced.assetId).toBe(modelId)
  expect(replaced.placeholder).toBeNull()
  expect(replaced.position).toEqual(figure.position)
  expect(replaced.rotation).toEqual(figure.rotation)
  expect(replaced.scale).toEqual(figure.scale)
  expect(replaced.planId).toBe(figure.planId)
  expect(chairAfter).toEqual(chair)
  expect(floorAfter).toEqual(floor)
  expect(replacedScene.camera).toEqual(scene.camera)
  expect(replacedScene.environment).toEqual(scene.environment)
  await expect(page.getByTestId('scene-objects').getByRole('button', { name: /Standing figure/ })).toContainText(modelName)
  verifyConsole()
})

test('a blockout plan the artist rejects builds nothing at all', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const referenceName = `rejected-plan-${label}`

  await withWebMcp(page)
  await page.goto('/')
  const upload = await page.request.post('/api/assets/images', {
    headers: { 'X-Storyboard-Studio': '1' },
    multipart: { file: { name: `${referenceName}.png`, mimeType: 'image/png', buffer: ownReference(`reject-${label}`) } },
  })
  expect(upload.ok()).toBeTruthy()

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByTestId('scene-reference').getByLabel('Scene reference').selectOption({ label: referenceName })

  const context = await callTool(page, 'get_director_context', {})
  const reference = context.data!.reference as { contentHash: string }
  const proposed = await callTool(page, 'propose_scene_blockout', {
    observedReferenceHash: reference.contentHash,
    title: `Unwanted ${label}`, summary: 'A reading of the reference the artist does not want.',
    items: [{ role: 'Crate', shape: 'Box', size: [1, 1, 1], confidence: 'Approximate' }],
    idempotencyKey: `rejected-${label}-${Date.now()}`,
  })
  expect(proposed.ok).toBeTruthy()

  const scenesBefore = await (await page.request.get('/api/scenes')).json()
  const staged = page.getByTestId('scene-blockouts')
  await expect(staged.getByTestId('scene-blockout').first()).toContainText('Crate')
  await staged.getByRole('button', { name: 'Reject' }).first().click()
  await expect(staged.getByTestId('scene-blockout').first()).toContainText('Rejected')

  // No scene appeared, and the open one is untouched.
  const scenesAfter = await (await page.request.get('/api/scenes')).json()
  expect(scenesAfter.length).toBe(scenesBefore.length)
  await expect(page.getByTestId('scene-object-count')).toContainText('0 objects')
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  verifyConsole()
})

test('an agent plans a seated person and an image card, and the artist builds them like hand-placed ones', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const referenceName = `tavern-read-${label}`
  const pictureName = `tavern-wall-${label}`

  await withWebMcp(page)
  await page.goto('/')
  for (const [name, seed] of [[referenceName, `tavern-${label}`], [pictureName, `wall-${label}`]]) {
    const upload = await page.request.post('/api/assets/images', {
      headers: { 'X-Storyboard-Studio': '1' },
      multipart: { file: { name: `${name}.png`, mimeType: 'image/png', buffer: ownReference(seed) } },
    })
    expect(upload.ok()).toBeTruthy()
  }
  const images = await (await page.request.get('/api/assets')).json() as { id: string; displayName: string; contentHash: string }[]
  const picture = images.find(asset => asset.displayName === pictureName)!

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByTestId('scene-reference').getByLabel('Scene reference').selectOption({ label: referenceName })
  const context = await callTool(page, 'get_director_context', {})
  const reference = context.data!.reference as { contentHash: string }

  const plansBefore = await (await page.request.get('/api/scene-blockouts')).json() as unknown[]
  // A card has to show a picture this project holds. The refusal stages nothing.
  const refused = await callTool(page, 'propose_scene_blockout', {
    observedReferenceHash: reference.contentHash, title: `Ghost card ${label}`, summary: 'A card citing no picture here.',
    items: [
      { role: 'Seated patron', shape: 'Person', size: [0.5, 1.75, 0.3], pose: 'Seated' },
      { role: 'Ghost wall', shape: 'Card', size: [2, 2, 0.01], imageAssetId: crypto.randomUUID() },
    ],
    idempotencyKey: `ghost-card-${label}-${Date.now()}`,
  })
  expect(refused.ok).toBe(false)
  expect(refused.code).toBe('card_image_not_found')
  expect(await (await page.request.get('/api/scene-blockouts')).json()).toHaveLength(plansBefore.length)

  const proposed = await callTool(page, 'propose_scene_blockout', {
    observedReferenceHash: reference.contentHash,
    title: `Tavern corner ${label}`,
    summary: 'A patron seated at the bar in front of the painted back wall.',
    items: [
      { role: 'Seated patron', shape: 'Person', size: [0.5, 1.75, 0.3], pose: 'Seated', position: [0.8, 0.875, 0], confidence: 'Approximate' },
      { role: 'Back wall', shape: 'Card', size: [2, 2, 0.01], imageAssetId: picture.id, position: [0, 1, -3], confidence: 'Certain' },
    ],
    idempotencyKey: `tavern-corner-${label}-${Date.now()}`,
  })
  expect(proposed.ok).toBeTruthy()

  // Staging built nothing. The plan says which pose and which picture it means.
  await expect(page.getByTestId('scene-object-count')).toContainText('0 objects')
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  const plan = page.getByTestId('scene-blockouts').getByTestId('scene-blockout').filter({ hasText: `Tavern corner ${label}` })
  await expect(plan).toContainText('Person stand-in 0.50 × 1.75 × 0.30 m · seated pose')
  await expect(plan).toContainText(`Image card 2.00 × 2.00 × 0.01 m showing ${pictureName}`)

  await plan.getByRole('button', { name: 'Build blockout scene' }).click()
  await expect(page.getByTestId('scene-object-count')).toContainText('2 objects')
  const stage = page.getByTestId('scene-stage')
  await expect(stage).toHaveAttribute('data-blockouts', '2')
  await expect(stage).toHaveAttribute('data-cards-ready', '1')
  const objects = page.getByTestId('scene-objects')
  const placement = page.getByTestId('scene-placement')
  await expect(objects.getByRole('button', { name: /Seated patron/ })).toContainText('Person stand-in')
  await expect(objects.getByRole('button', { name: /Back wall/ })).toContainText('Image card')
  await objects.getByRole('button', { name: /Seated patron/ }).click()
  await expect(placement.getByLabel('Stand-in pose')).toHaveValue('Seated')

  // The artist places the same two stand-ins by hand beside them.
  await objects.getByRole('button', { name: 'Add person stand-in' }).click()
  await placement.getByLabel('Stand-in pose').selectOption('Seated')
  await placement.getByLabel('position X', { exact: true }).fill('-0.8')
  await objects.getByLabel('Add image card').selectOption({ label: pictureName })
  await placement.getByLabel('position X', { exact: true }).fill('2.5')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')

  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByTestId('scene-object-count')).toContainText('4 objects')
  await expect(page.getByTestId('scene-built-from')).toContainText(referenceName)
  await expect(stage).toHaveAttribute('data-blockouts', '4')
  await expect(stage).toHaveAttribute('data-cards-ready', '2')
  await objects.getByRole('button', { name: /Seated patron/ }).click()
  await expect(placement.getByLabel('Stand-in pose')).toHaveValue('Seated')

  const scenes = await (await page.request.get('/api/scenes')).json() as { id: string; name: string }[]
  const built = scenes.find(item => item.name === `Tavern corner ${label}`)!
  const scene = await (await page.request.get(`/api/scenes/${built.id}`)).json() as {
    instances: { name: string; planId: string | null; position: number[]; placeholder: Record<string, unknown> }[]
  }
  const named = (name: string) => scene.instances.find(instance => instance.name === name)!
  const planned = { person: named('Seated patron'), card: named('Back wall') }
  const byHand = { person: named('Person 1'), card: named(pictureName) }
  expect(planned.person.planId).toBeTruthy()
  expect(byHand.person.planId).toBeNull()
  // What the plan built is the same stand-in the artist placed, pose and picture included.
  expect(planned.person.placeholder).toEqual({ shape: 'Person', size: [0.5, 1.75, 0.3], pose: 'Seated' })
  expect(byHand.person.placeholder).toEqual(planned.person.placeholder)
  expect(planned.card.placeholder).toEqual({
    shape: 'Card', size: [2, 2, 0.01], imageAssetId: picture.id,
    imageUrl: `/api/assets/${picture.id}/content`, imageContentHash: picture.contentHash,
  })
  expect(byHand.card.placeholder).toEqual(planned.card.placeholder)
  expect(planned.person.position).toEqual([0.8, 0.875, 0])
  await page.getByRole('button', { name: 'Frame all' }).click()
  await page.screenshot({ path: testInfo.outputPath('blockout-person-card.png'), fullPage: true })
  verifyConsole()
})

test('an agent finds a library picture that is not the reference and puts it on a card the artist builds', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  // Unique per run, so the search sees only this journey's pictures.
  const run = `quay-${label}-${Date.now()}`
  const [referenceName, skyName, oldName] = [`${run}-read`, `${run}-sky`, `${run}-old`]

  await withWebMcp(page)
  await page.goto('/')
  const uploaded: Record<string, { id: string; contentHash: string; width: number; height: number }> = {}
  for (const name of [referenceName, skyName, oldName]) {
    const upload = await page.request.post('/api/assets/images', {
      headers: { 'X-Storyboard-Studio': '1' },
      multipart: { file: { name: `${name}.png`, mimeType: 'image/png', buffer: ownReference(name) } },
    })
    expect(upload.ok()).toBeTruthy()
    uploaded[name] = await upload.json()
  }
  expect((await page.request.post(`/api/assets/${uploaded[oldName].id}/archive`, { headers: { 'X-Storyboard-Studio': '1' } })).ok()).toBeTruthy()

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByTestId('scene-reference').getByLabel('Scene reference').selectOption({ label: referenceName })
  const context = await callTool(page, 'get_director_context', {})
  const reference = context.data!.reference as { assetId: string; contentHash: string }

  // The director context names only the reference. The search finds the rest
  // of the project's current pictures, never the archived one.
  const plansBefore = await (await page.request.get('/api/scene-blockouts')).json() as unknown[]
  const assetsBefore = await (await page.request.get('/api/assets')).json() as unknown[]
  type Image = { assetId: string; name: string; contentHash: string; width: number; height: number; canShowOnSceneCard: boolean }
  const search = await callTool(page, 'search_project_images', { search: run, offset: 0, limit: 20 })
  expect(search.ok).toBe(true)
  expect(search.code).toBe('project_images_listed')
  const found = search.data as { images: Image[]; total: number; limit: number; generationAuthorized: boolean }
  expect(found.total).toBe(2)
  expect(found.generationAuthorized).toBe(false)
  expect(found.images.map(image => image.name).sort()).toEqual([referenceName, skyName])
  const sky = found.images.find(image => image.name === skyName)!
  expect(sky.assetId).not.toBe(reference.assetId)
  expect(sky).toMatchObject({
    assetId: uploaded[skyName].id, contentHash: uploaded[skyName].contentHash,
    width: uploaded[skyName].width, height: uploaded[skyName].height, canShowOnSceneCard: true,
  })
  const page1 = await callTool(page, 'search_project_images', { search: run, limit: 1 })
  expect((page1.data as { images: Image[] }).images).toHaveLength(1)

  // Searching staged, built, and imported nothing.
  await expect(page.getByTestId('scene-object-count')).toContainText('0 objects')
  expect(await (await page.request.get('/api/scene-blockouts')).json()).toHaveLength(plansBefore.length)
  expect(await (await page.request.get('/api/assets')).json()).toHaveLength(assetsBefore.length)

  const proposed = await callTool(page, 'propose_scene_blockout', {
    observedReferenceHash: reference.contentHash,
    title: `Quay ${label}`,
    summary: 'The evening sky the artist keeps in the library, behind the quay.',
    items: [{ role: 'Sky backdrop', shape: 'Card', size: [4, 2, 0.01], imageAssetId: sky.assetId, position: [0, 1, -4], confidence: 'Certain' }],
    idempotencyKey: `quay-${label}-${Date.now()}`,
  })
  expect(proposed.ok).toBeTruthy()
  await expect(page.getByTestId('scene-object-count')).toContainText('0 objects')
  const plan = page.getByTestId('scene-blockouts').getByTestId('scene-blockout').filter({ hasText: `Quay ${label}` })
  await expect(plan).toContainText(`Image card 4.00 × 2.00 × 0.01 m showing ${skyName}`)

  await plan.getByRole('button', { name: 'Build blockout scene' }).click()
  await expect(page.getByTestId('scene-object-count')).toContainText('1 object')
  const stage = page.getByTestId('scene-stage')
  await expect(stage).toHaveAttribute('data-cards-ready', '1')
  await expect(page.getByTestId('scene-objects').getByRole('button', { name: /Sky backdrop/ })).toContainText('Image card')

  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByTestId('scene-object-count')).toContainText('1 object')
  await expect(stage).toHaveAttribute('data-cards-ready', '1')
  const scenes = await (await page.request.get('/api/scenes')).json() as { id: string; name: string }[]
  const built = scenes.find(item => item.name === `Quay ${label}`)!
  const scene = await (await page.request.get(`/api/scenes/${built.id}`)).json() as { instances: { name: string; placeholder: Record<string, unknown> }[] }
  // The built card shows exactly the picture the search returned, by id and bytes.
  expect(scene.instances.find(instance => instance.name === 'Sky backdrop')!.placeholder).toEqual({
    shape: 'Card', size: [4, 2, 0.01], imageAssetId: sky.assetId,
    imageUrl: `/api/assets/${sky.assetId}/content`, imageContentHash: sky.contentHash,
  })
  await page.screenshot({ path: testInfo.outputPath('blockout-searched-card.png'), fullPage: true })
  verifyConsole()
})

test('two characters share one clip with their own settings, and a door swings on its pivot', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const characterName = `motion-figure-${label}`
  const clipName = `motion-clip-${label}`
  const propName = `motion-door-${label}`

  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('input[type="file"]').setInputFiles([
    { name: `${characterName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(figure, `motion-figure-${label}`) },
    { name: `${clipName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(clip, `motion-clip-${label}`) },
    { name: `${propName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, `motion-door-${label}`) },
  ])
  await expect(page.getByText('3 assets imported into the library.')).toBeVisible()

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')

  // Two characters of the same model, and a door.
  const objects = page.getByTestId('scene-objects')
  const placement = page.getByTestId('scene-placement')
  const motion = page.getByTestId('scene-motion')

  await objects.getByLabel('Add model to scene').selectOption({ label: characterName })
  await expect(objects.getByRole('button', { name: /Lead|motion-figure/ }).first()).toBeVisible()
  await placement.getByLabel('Object name').fill('Lead')
  await placement.getByLabel('position X').fill('-2')
  await motion.getByLabel('Clip source').selectOption({ label: clipName })
  await motion.getByLabel('Clip', { exact: true }).selectOption('Arm raise')
  await expect(page.getByTestId('scene-clip')).toContainText('Arm raise')

  await objects.getByLabel('Add model to scene').selectOption({ label: characterName })
  await placement.getByLabel('Object name').fill('Double')
  await placement.getByLabel('position X').fill('2')
  await motion.getByLabel('Clip source').selectOption({ label: clipName })
  await motion.getByLabel('Clip', { exact: true }).selectOption('Arm raise')
  // The double is trimmed and sped: the same clip, its own settings.
  await motion.getByLabel('Clip start').fill('0.5')
  await motion.getByLabel('Clip end').fill('1.5')
  await motion.getByLabel('Clip speed').fill('2')
  await motion.getByLabel('Loop').check()

  await objects.getByLabel('Add model to scene').selectOption({ label: propName })
  await placement.getByLabel('Object name').fill('Door')
  await placement.getByLabel('position X').fill('5')
  // Turned a quarter and stretched to twice its width, so the door's own hinge
  // edge is not where a pivot read in scene axes would put it.
  await placement.getByLabel('rotation Y').fill('1.5708')
  await placement.getByLabel('scale X').fill('2')
  await motion.getByTestId('scene-add-motion').click()
  await motion.getByLabel('pivot X').fill('-1')
  await motion.getByLabel('Motion to').fill('1.5708')
  await motion.getByLabel('Motion seconds').fill('2')
  // A new swing is on the object's own hinge from the start, before any save.
  await expect(motion.getByText('Pivot (metres, in this object\'s own space)')).toBeVisible()
  await expect(motion.getByTestId('scene-motion-legacy')).toHaveCount(0)

  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')

  // Scrub to a known time. What the view has on screen is held against what the
  // service says is true at that time, object by object.
  await motion.getByLabel('Playback time').fill('1')
  await expect(page.getByTestId('scene-playhead')).toContainText('1.00 s')

  const scenes = await (await page.request.get('/api/scenes')).json()
  const scene = await (await page.request.get(`/api/scenes/${scenes[0].id}`)).json()
  const lead = scene.instances.find((instance: { name: string }) => instance.name === 'Lead')
  const stunt = scene.instances.find((instance: { name: string }) => instance.name === 'Double')
  const door = scene.instances.find((instance: { name: string }) => instance.name === 'Door')

  const sample = async (instanceId: string, time: number) =>
    (await (await page.request.get(`/api/scenes/${scene.id}/instances/${instanceId}/motion-sample?time=${time}`)).json())

  const leadSample = await sample(lead.id, 1)
  const doubleSample = await sample(stunt.id, 1)
  const leadHand = leadSample.joints.find((joint: { bone: string }) => joint.bone === 'LeftHand').position
  const doubleHand = doubleSample.joints.find((joint: { bone: string }) => joint.bone === 'LeftHand').position
  // One clip, two objects, two different places in it.
  expect(leadHand).not.toEqual(doubleHand)

  const stage = page.getByTestId('scene-stage')
  // Two skinned objects, two skeletons. One shared skeleton would pose them
  // identically however separate their settings are.
  await expect.poll(async () => stage.evaluate(node => node.dataset.skinned)).toBe('2')
  await expect(stage).toHaveAttribute('data-skeletons', '2')
  const posed = async () => JSON.parse((await stage.evaluate(node => node.dataset.posed)) ?? '{}')
  await expect.poll(async () => Object.keys(await posed()).length).toBeGreaterThanOrEqual(3)
  const onScreen = await posed()

  // The character's hand on screen is where the service says it is. Positions
  // are in the model's own space in the sample and in scene space on screen,
  // so the object's placement is what relates them.
  const near = (a: number, b: number) => Math.abs(a - b) < 0.05
  expect(near(onScreen[lead.id][0], leadHand[0] + lead.position[0])).toBeTruthy()
  expect(near(onScreen[lead.id][1], leadHand[1])).toBeTruthy()
  expect(near(onScreen[stunt.id][0], doubleHand[0] + stunt.position[0])).toBeTruthy()

  // The door swings about the pivot it declared in its own space: its own
  // edge, 2 m out along its own X, which its turn puts at scene (5, 0, 2).
  // That edge is the one point that does not move.
  const doorSample = await sample(door.id, 2)
  expect(doorSample.kind).toBe('RigidPart')
  expect(doorSample.rotation[1]).toBeCloseTo(3.1416, 3)
  for (const time of [0, 1, 2]) {
    const swung = await sample(door.id, time)
    expect(swung.position[0] - 2 * Math.cos(swung.rotation[1])).toBeCloseTo(5, 3)
    expect(swung.position[2] + 2 * Math.sin(swung.rotation[1])).toBeCloseTo(2, 3)
  }
  // And the view draws the door where the service says it is at the playhead.
  const doorNow = await sample(door.id, 1)
  onScreen[door.id].forEach((value: number, axis: number) => expect(value).toBeCloseTo(doorNow.position[axis], 3))

  // Playing and pausing changes what is drawn and nothing else: the scene is
  // still saved, at the version it was saved at.
  await motion.getByTestId('scene-play').click()
  await expect(page.getByTestId('scene-play')).toContainText('Pause')
  await motion.getByTestId('scene-play').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')
  await expect(page.getByTestId('scene-save')).toBeDisabled()

  // Bindings and timing reopen exactly as they were saved.
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByTestId('scene-objects').getByRole('button', { name: /Double/ }).click()
  await expect(page.getByTestId('scene-clip')).toContainText('Arm raise')
  await expect(page.getByTestId('scene-motion').getByLabel('Clip speed')).toHaveValue('2')
  await expect(page.getByTestId('scene-motion').getByLabel('Loop')).toBeChecked()
  verifyConsole()
})

test('a swing saved before the hinge was the object\'s own draws as it did until the artist changes it over', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const name = `Old hatch ${testInfo.project.name}`
  await page.goto('/')
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const createdResponse = page.waitForResponse(response => response.url().endsWith('/api/scenes') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'New scene' }).click()
  const created = await (await createdResponse).json() as { id: string; version: number; name: string; camera: unknown; environment: unknown }
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(created.name)

  // A hatch tilted off its swing axis, as the upgrade leaves one that no pivot
  // of its own reproduces: still under the rules it was saved with.
  const hatch = crypto.randomUUID()
  const seeded = await page.request.put(`/api/scenes/${created.id}`, {
    headers: { 'X-Storyboard-Studio': '1' },
    data: {
      expectedVersion: created.version, name, camera: created.camera, environment: created.environment,
      instances: [{
        id: hatch, assetId: null, name: 'Hatch', position: [0.5, 0.4, 1], rotation: [0.5, 0.3, 0.2], scale: [1, 1, 1],
        placeholder: { shape: 'Box', size: [1, 0.1, 1] },
        motion: { pivot: [0.5, 0, 0], axis: 'Z', fromRadians: 0, toRadians: 0.9, seconds: 2, pingPong: false, motionVersion: 1 },
      }],
    },
  })
  expect(seeded.ok()).toBe(true)
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(name)
  // On a tablet the list sits under the view and moves down as the view loads.
  await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')
  const row = page.getByTestId('scene-objects').getByRole('button', { name: /Hatch/ })
  await row.click()
  await expect(row).toHaveAttribute('aria-pressed', 'true')

  const motion = page.getByTestId('scene-motion')
  const stage = page.getByTestId('scene-stage')
  const drawn = async () => (JSON.parse((await stage.evaluate(node => node.dataset.posed)) ?? '{}') as Record<string, number[]>)[hatch]
  const said = async (time: number) =>
    (await (await page.request.get(`/api/scenes/${created.id}/instances/${hatch}/motion-sample?time=${time}`)).json() as { position: number[] }).position

  // Where the build before the change drew it at its end: recorded, not computed.
  const before = [0.6892, 0.0083, 1]
  await motion.getByLabel('Playback time').fill('2')
  await expect.poll(async () => (await drawn())?.map(value => value.toFixed(3))).toEqual(before.map(value => value.toFixed(3)))
  await expect(motion.getByText('Pivot (metres, along the scene\'s axes)')).toBeVisible()
  await expect(motion.getByTestId('scene-motion-legacy')).toContainText('swings exactly as it was drawn')
  await motion.getByTestId('scene-motion-legacy').scrollIntoViewIfNeeded()
  await page.screenshot({ path: testInfo.outputPath('old-swing.png'), fullPage: true })

  // Opening and saving it never re-reads it.
  await page.getByTestId('scene-placement').getByLabel('Object name').fill('Old hatch')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 3')
  await expect(motion.getByTestId('scene-motion-legacy')).toBeVisible()
  expect((await said(2)).map(value => value.toFixed(3))).toEqual(before.map(value => value.toFixed(3)))

  // Changing it over is the artist's own act: the view moves at once, the scene
  // only when it is saved, and then the two agree.
  await motion.getByRole('button', { name: 'Use the object\'s own hinge' }).click()
  await expect(motion.getByTestId('scene-motion-legacy')).toHaveCount(0)
  await expect.poll(async () => Math.abs((await drawn())[2] - before[2])).toBeGreaterThan(0.05)
  expect((await said(2)).map(value => value.toFixed(3))).toEqual(before.map(value => value.toFixed(3)))
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 4')
  const after = await said(2)
  await expect.poll(async () => (await drawn()).every((value, axis) => Math.abs(value - after[axis]) < 0.0002)).toBe(true)
  verifyConsole()
})

test('a scene still waits for the clips it plays, so it never shows a rest pose', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = testInfo.project.name
  const characterName = `still-figure-${label}`
  const clipName = `still-clip-${label}`

  await page.goto('/')
  const targetShot = (await (await page.request.get('/api/studio')).json()).shots[0]
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('input[type="file"]').setInputFiles([
    { name: `${characterName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(figure, `still-figure-${label}`) },
    { name: `${clipName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(clip, `still-clip-${label}`) },
  ])
  await expect(page.getByText('2 assets imported into the library.')).toBeVisible()

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByTestId('scene-objects').getByLabel('Add model to scene').selectOption({ label: characterName })
  const motion = page.getByTestId('scene-motion')
  await motion.getByLabel('Clip source').selectOption({ label: clipName })
  await motion.getByLabel('Clip', { exact: true }).selectOption('Arm raise')
  await expect(page.getByTestId('scene-clip')).toContainText('Arm raise')
  const saved = page.waitForResponse(response => response.request().method() === 'PUT' && /\/api\/scenes\/[^/]+$/.test(new URL(response.url()).pathname) && response.ok())
  await page.getByTestId('scene-save').click()
  const sceneId = (await (await saved).json()).id as string

  // Reopen the studio with the clip's file held back, as a slow disk or a
  // large clip would. A still taken now would show the rig in its rest pose.
  const assets = await (await page.request.get('/api/assets')).json() as Array<{ id: string; displayName: string }>
  const clipAsset = assets.find(asset => asset.displayName === clipName)!
  let release!: () => void
  const held = new Promise<void>(resolve => { release = resolve })
  let clipServed = false
  await page.route(`**/api/assets/${clipAsset.id}/content`, async route => { await held; clipServed = true; await route.continue() })
  const stills: string[] = []
  page.on('request', request => {
    if (request.method() === 'POST' && /\/api\/scenes\/[^/]+\/shot-stills$/.test(new URL(request.url()).pathname))
      stills.push(clipServed ? 'after the clip' : 'before the clip')
  })
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const picker = page.getByLabel('Open scene')
  if (await picker.count()) await picker.selectOption(sceneId)
  await expect(page.getByTestId('scene-stage')).toHaveAttribute('data-objects', '1')

  const shotSetup = page.getByTestId('scene-shot')
  await shotSetup.getByLabel('Scene shot').selectOption(targetShot.id)
  await shotSetup.getByLabel('Shot still time').fill('1')
  await shotSetup.getByRole('button', { name: 'Render still for review' }).click()
  await page.waitForTimeout(1500)
  expect(stills).toEqual([])

  release()
  await expect(page.getByTestId('review-workspace')).toBeVisible()
  expect(stills).toEqual(['after the clip'])
  await page.unroute(`**/api/assets/${clipAsset.id}/content`)
  verifyConsole()
})

test('a clip for another skeleton is refused before anything plays', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/, /400 \(Bad Request\)/])
  const label = testInfo.project.name
  const propName = `mismatch-prop-${label}`
  const clipName = `mismatch-clip-${label}`

  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('input[type="file"]').setInputFiles([
    { name: `${propName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, `mismatch-prop-${label}`) },
    { name: `${clipName}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(clip, `mismatch-clip-${label}`) },
  ])
  await expect(page.getByText('2 assets imported into the library.')).toBeVisible()

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await page.getByTestId('scene-objects').getByLabel('Add model to scene').selectOption({ label: propName })
  await page.getByTestId('scene-placement').getByLabel('Object name').fill('Crate')

  // A crate has no skeleton, so a character clip is refused by the save rather
  // than played against nothing.
  const motion = page.getByTestId('scene-motion')
  await motion.getByLabel('Clip source').selectOption({ label: clipName })
  await motion.getByLabel('Clip', { exact: true }).selectOption('Arm raise')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-error')).toContainText('skeleton')
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  verifyConsole()
})
