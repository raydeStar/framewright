import { expect, test, type Page } from '@playwright/test'

/**
 * B05, Cut out, in the real application. The server's own answer comes first:
 * this test server pins ComfyUI off, so Cut out says it is off and offers
 * nothing to press. ComfyUI's answers are then stood in at the route, so the
 * panel's other states and the one explicit request can be seen without a
 * GPU. The backend tests prove what the job does with ComfyUI's result.
 */
function failOnConsoleErrors(page: Page, allowed: RegExp[] = []) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
}

/** A picture nobody else in this run owns; the store is content addressed. */
function ownPicture(label: string) {
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=', 'base64')
  return Buffer.concat([png, Buffer.from(`cutout-${label}`, 'utf8')])
}

async function openPicture(page: Page, name: string) {
  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('.asset-hero input[type="file"]').setInputFiles({ name: `${name}.png`, mimeType: 'image/png', buffer: ownPicture(name) })
  await expect(page.getByText('1 asset imported into the library.')).toBeVisible()
  await page.getByRole('button', { name: /^Images/ }).click()
  await page.getByRole('button', { name: `Open ${name}` }).click()
}

test('cut out says it is off, names what ComfyUI lacks, and sends the picture only when asked', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page)
  const name = `cutout-source-${testInfo.project.name}`
  const posted: string[] = []
  page.on('request', request => { if (request.method() === 'POST' && request.url().includes('/cutout')) posted.push(request.url()) })
  await openPicture(page, name)

  // The real server: Cut out is off until Production setup turns it on.
  const panel = page.getByTestId('cutout-picture')
  await expect(panel.getByTestId('cutout-readiness')).toHaveAttribute('data-state', 'Off')
  await expect(panel.getByTestId('cutout-readiness')).toContainText('Production setup')
  await expect(panel.getByTestId('cutout-action')).toHaveCount(0)
  await expect(panel).toContainText('Import revision takes a PNG with transparency')

  // The picture shows over a checkerboard, so a transparent background would read as one.
  const backdrop = await page.locator('.image-revision-canvas img').evaluate(image => getComputedStyle(image).backgroundImage)
  expect(backdrop).toContain('conic-gradient')

  // ComfyUI lacks the model: the panel says which file and where it goes.
  const assetId = (await page.request.get('/api/assets').then(response => response.json()) as { id: string; originalFileName: string }[])
    .find(asset => asset.originalFileName === `${name}.png`)!.id
  let readiness = {
    assetId, canCutOut: false, state: 'Missing', model: 'birefnet.safetensors', missingNodes: [] as string[],
    detail: 'ComfyUI cannot cut out yet: it needs birefnet.safetensors. Install it, then check again.',
    missingModels: [{ file: 'birefnet.safetensors', node: 'LoadBackgroundRemovalModel', folder: 'background_removal' }],
  }
  await page.route(`**/api/assets/${assetId}/cutout-readiness`, route => route.fulfill({ json: readiness }))
  await panel.getByRole('button', { name: 'Check again' }).click()
  await expect(panel.getByTestId('cutout-readiness')).toHaveAttribute('data-state', 'Missing')
  await expect(panel.getByRole('list', { name: 'Files ComfyUI needs' })).toContainText('birefnet.safetensors in ComfyUI/models/background_removal')
  await expect(panel.getByTestId('cutout-action')).toHaveCount(0)

  // Once ComfyUI has it, the one button queues one cut out.
  readiness = { ...readiness, canCutOut: true, state: 'Ready', missingModels: [], detail: 'ComfyUI has birefnet.safetensors. Cut out makes a new revision of this picture with a transparent background; this version stays in the stack.' }
  const job = {
    id: crypto.randomUUID(), shotId: '00000000-0000-0000-0000-000000000000', shotCode: name, kind: 'Cut out', state: 'Queued',
    progress: 0, phase: 'Frozen image request queued', backend: 'ComfyUI cut out', createdAt: new Date().toISOString(), workType: 'Asset',
  }
  await page.route(`**/api/assets/${assetId}/cutout`, route => route.fulfill({ status: 202, json: job }))
  // The panel follows its job. This one fails the way a result without
  // transparency does, and the panel says so instead of waiting forever.
  let looks = 0
  await page.route(`**/api/jobs/${job.id}`, route => route.fulfill({ json: ++looks < 2 ? { ...job, state: 'Running', progress: 40 } : {
    ...job, state: 'Failed', progress: 84, error: 'ComfyUI returned the picture without transparency, so nothing was cut out.',
  } }))
  await panel.getByRole('button', { name: 'Check again' }).click()
  await expect(panel.getByTestId('cutout-readiness')).toHaveAttribute('data-state', 'Ready')
  expect(posted).toEqual([])
  await panel.getByTestId('cutout-action').click()
  await expect(panel.getByTestId('cutout-queued')).toBeVisible()
  await expect(panel.getByTestId('cutout-action')).toHaveCount(0)
  expect(posted).toHaveLength(1)
  await expect(panel.getByRole('alert')).toContainText('The cut out did not finish: ComfyUI returned the picture without transparency')
  await expect(panel.getByTestId('cutout-queued')).toHaveCount(0)
  await expect(panel.getByTestId('cutout-action')).toBeVisible()
  expect(looks).toBeGreaterThanOrEqual(2)
  expect(posted).toHaveLength(1)
  verifyConsole()
})

test('production setup has its own cut out switch, saved with the rest', async ({ page }) => {
  const verifyConsole = failOnConsoleErrors(page)
  let saved: Record<string, unknown> | undefined
  // The switch is the artist's; this test reads what Save would send and
  // leaves the shared test server's settings as they were.
  await page.route('**/api/setup/generation', async route => {
    if (route.request().method() !== 'PUT') return route.fallback()
    saved = route.request().postDataJSON()
    const current = await (await page.request.get('/api/setup/generation')).json()
    await route.fulfill({ json: { ...current, comfyUi: { ...current.comfyUi, cutoutEnabled: true } } })
  })
  await page.goto('/?setup=1')
  const settings = page.getByTestId('generation-settings')
  const toggle = settings.getByRole('switch', { name: /Cut out backgrounds with ComfyUI/ })
  await expect(toggle).toBeVisible()
  await expect(toggle).not.toBeChecked()
  await expect(settings).toContainText('birefnet.safetensors (MIT, 444 MB) in ComfyUI/models/background_removal')
  await toggle.click()
  await expect(toggle).toBeChecked()
  await settings.getByRole('button', { name: /^Save/ }).click()
  await expect.poll(() => saved?.comfyUiCutoutEnabled).toBe(true)
  expect(saved?.comfyUiImagesEnabled).toBe(false)
  verifyConsole()
})

test('an image card tells a cut out from the picture it came from', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page)
  const name = `cutout-stack-${testInfo.project.name}`
  const upload = async (suffix: string) => {
    const response = await page.request.post('/api/assets/images', {
      headers: { 'X-Storyboard-Studio': '1' },
      multipart: { file: { name: `${name}.png`, mimeType: 'image/png', buffer: ownPicture(`${name}-${suffix}`) } },
    })
    expect(response.ok()).toBe(true)
    return await response.json() as { id: string }
  }
  const original = await upload('original')
  const cut = await upload('cut')
  const revised = await page.request.post(`/api/assets/${original.id}/revisions`, {
    headers: { 'X-Storyboard-Studio': '1' }, data: { assetId: cut.id, prompt: 'Cut out of v1', engine: 'ComfyUI cut out' },
  })
  expect(revised.ok()).toBe(true)

  await page.goto('/')
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')
  const picker = page.getByTestId('scene-objects').getByLabel('Add image card')
  const labels = (await picker.locator('option').allTextContents()).filter(text => text.startsWith(name))
  expect(labels.sort()).toEqual([`${name} · v1`, `${name} · v2 · current`])
  await picker.selectOption({ label: `${name} · v2 · current` })
  await expect(page.getByTestId('scene-placement')).toContainText(`Image card · ${name} · v2 · current`)
  verifyConsole()
})

test('a finished cut out appears in the open stack as the current revision', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page)
  const name = `cutout-finish-${testInfo.project.name}`
  await openPicture(page, name)
  const panel = page.getByTestId('cutout-picture')
  await expect(page.getByText('1 version', { exact: true })).toBeVisible()
  const source = (await page.request.get('/api/assets').then(response => response.json()) as { id: string; originalFileName: string }[])
    .find(asset => asset.originalFileName === `${name}.png`)!

  // Stand in for ComfyUI's half: the job's result is a real revision in the
  // stack, made while the picture is open, so only the panel can tell the
  // open stack about it.
  const result = await (await page.request.post('/api/assets/images', {
    headers: { 'X-Storyboard-Studio': '1' },
    multipart: { file: { name: `${name}-cut.png`, mimeType: 'image/png', buffer: ownPicture(`${name}-cut`) } },
  })).json() as { id: string }
  await page.route(`**/api/assets/${source.id}/cutout-readiness`, route => route.fulfill({ json: {
    assetId: source.id, canCutOut: true, state: 'Ready', model: 'birefnet.safetensors', missingNodes: [], missingModels: [], detail: 'ComfyUI has birefnet.safetensors.',
  } }))
  const job = {
    id: crypto.randomUUID(), shotId: '00000000-0000-0000-0000-000000000000', shotCode: name, kind: 'Cut out', state: 'Queued',
    progress: 0, phase: 'Frozen image request queued', backend: 'ComfyUI cut out', createdAt: new Date().toISOString(), workType: 'Asset',
  }
  await page.route(`**/api/assets/${source.id}/cutout`, async route => {
    const revised = await page.request.post(`/api/assets/${source.id}/revisions`, {
      headers: { 'X-Storyboard-Studio': '1' }, data: { assetId: result.id, prompt: 'Cut out of v1', engine: 'ComfyUI cut out' },
    })
    expect(revised.ok()).toBe(true)
    await route.fulfill({ status: 202, json: job })
  })
  await page.route(`**/api/jobs/${job.id}`, route => route.fulfill({ json: { ...job, state: 'Completed', progress: 100, outputAssetId: result.id } }))
  await panel.getByRole('button', { name: 'Check again' }).click()
  await panel.getByTestId('cutout-action').click()

  await expect(page.getByText('2 versions', { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: /^v2/ })).toHaveClass(/active/)
  await expect(page.locator('.image-revision-canvas img')).toHaveAttribute('src', new RegExp(result.id))
  verifyConsole()
})
