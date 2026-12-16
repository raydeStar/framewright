import { expect, test, type Page } from '@playwright/test'

/**
 * B06, New angle, in the real application. This test server pins ComfyUI
 * off, so the panel first says New angle is off and offers nothing to press.
 * The engine's readiness and ComfyUI's half are then stood in at the route,
 * so the orbit, the shot choice, the checks, and the one explicit Generate can
 * be seen without a GPU. The backend tests prove what ComfyUI is sent and
 * where the draft lands.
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

function ownPicture(label: string) {
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=', 'base64')
  return Buffer.concat([png, Buffer.from(`new-angle-${label}`, 'utf8')])
}

async function openPicture(page: Page, name: string) {
  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('.asset-hero input[type="file"]').setInputFiles({ name: `${name}.png`, mimeType: 'image/png', buffer: ownPicture(name) })
  await expect(page.getByText('1 asset imported into the library.')).toBeVisible()
  await page.getByRole('button', { name: /^Images/ }).click()
  await page.getByRole('button', { name: `Open ${name}` }).click()
}

const lora = 'qwen-image-edit-2511-multiple-angles-lora.safetensors'

test('new angle turns on an orbit, needs a shot, and sends one frozen packet only on Generate', async ({ page }, testInfo) => {
  // A stale shot is answered with 409, which the browser reports as a failed load.
  const verifyConsole = failOnConsoleErrors(page, [/409 \(Conflict\)/])
  const name = `new-angle-source-${testInfo.project.name}`
  const prepared: Record<string, unknown>[] = []
  const dispatched: string[] = []
  page.on('request', request => { if (request.method() === 'POST' && request.url().includes('/dispatch')) dispatched.push(request.url()) })
  await openPicture(page, name)

  // The real server: New angle is off until Production setup turns it on.
  const panel = page.getByTestId('new-angle-picture')
  await expect(panel.getByTestId('new-angle-readiness')).toHaveAttribute('data-state', 'Protected')
  await expect(panel.getByTestId('new-angle-readiness')).toContainText(lora)
  await expect(panel.getByTestId('new-angle-action')).toHaveCount(0)

  // The orbit starts straight on, turns in 45-degree stops, and wraps.
  const stops = panel.getByRole('radiogroup', { name: 'Where the camera stands around the subject' })
  await expect(stops.getByRole('radio')).toHaveCount(8)
  await expect(stops.getByRole('radio', { name: 'Front view' })).toHaveAttribute('aria-checked', 'true')
  await expect(panel.getByTestId('new-angle-view')).toHaveText('front view, eye-level shot, medium shot')
  await panel.getByRole('button', { name: 'Turn right 45°' }).click()
  await expect(stops.getByRole('radio', { name: 'Front-right quarter view' })).toHaveAttribute('aria-checked', 'true')
  await stops.getByRole('radio', { name: 'Front-right quarter view' }).focus()
  await page.keyboard.press('ArrowLeft')
  await page.keyboard.press('ArrowLeft')
  await expect(stops.getByRole('radio', { name: 'Front-left quarter view' })).toHaveAttribute('aria-checked', 'true')
  await expect(stops.getByRole('radio', { name: 'Front-left quarter view' })).toBeFocused()
  await stops.getByRole('radio', { name: 'Back view' }).click()
  await panel.getByRole('group', { name: 'Tilt' }).getByLabel('Top').check()
  await panel.getByRole('group', { name: 'Zoom' }).getByLabel('Close').check()
  await expect(panel.getByTestId('new-angle-view')).toHaveText('back view, high-angle shot, close-up')
  // Each radio sits beside its word at a size a finger can find. WebKit once
  // squeezed them to nothing, and the inspector's field styles once stretched
  // them over their words.
  for (const label of await panel.locator('.new-angle-choice label').all()) {
    const radio = (await label.locator('input').boundingBox())!
    expect(radio.width).toBeGreaterThanOrEqual(12)
    expect(radio.width).toBeLessThanOrEqual(24)
    expect(await label.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true)
  }

  // ComfyUI is on: the action waits for a shot.
  const engines = await (await page.request.get('/api/generation/adapters')).json() as { id: string }[]
  await page.route('**/api/generation/adapters', route => route.fulfill({ json: engines.map(engine => engine.id === 'comfyui-new-angle'
    ? { ...engine, state: 'Ready', canDispatch: true, detail: 'Ready.' } : engine) }))
  await panel.getByRole('button', { name: 'Check again' }).click()
  const action = panel.getByTestId('new-angle-action')
  await expect(action).toBeDisabled()
  await expect(action).toHaveText('Choose a shot to generate')
  const studio = await (await page.request.get('/api/studio')).json() as { shots: { id: string; code: string; version: number }[] }
  const target = studio.shots[1]
  await panel.getByLabel('Shot for the new angle draft').selectOption(target.id)
  await expect(action).toHaveText(`Generate new angle on ${target.code}`)

  // The checks find the LoRA missing: nothing is dispatched, and the panel says which file.
  const manifest = { id: crypto.randomUUID(), manifestHash: 'a'.repeat(64), state: 'Prepared', shotId: target.id, shotCode: target.code }
  let preflight = { ready: false, checks: [{ state: 'Block', title: "ComfyUI has this workflow's nodes and models", detail: `ComfyUI needs ${lora} in ComfyUI/models/loras.` }] }
  await page.route(`**/api/shots/${target.id}/new-angle`, async route => { prepared.push(route.request().postDataJSON()); await route.fulfill({ json: manifest }) })
  await page.route(`**/api/manifests/${manifest.id}/preflight*`, route => route.fulfill({ json: preflight }))
  await action.click()
  await expect(panel.getByRole('alert')).toContainText(`${lora} in ComfyUI/models/loras`)
  expect(dispatched).toEqual([])
  expect(prepared[0]).toEqual({ expectedShotVersion: target.version, sourceAssetId: expect.any(String), rotate: 180, tilt: 'Top', zoom: 'Close' })

  // With the LoRA in place, Generate sends the packet once and follows its job.
  preflight = { ready: true, checks: [] }
  const job = {
    id: crypto.randomUUID(), shotId: target.id, shotCode: target.code, kind: 'New angle', state: 'Queued', progress: 0,
    phase: 'Frozen manifest queued', backend: 'ComfyUI new angle', createdAt: new Date().toISOString(), adapterId: 'comfyui-new-angle', manifestId: manifest.id, attempt: 1,
  }
  await page.route(`**/api/manifests/${manifest.id}/dispatch`, route => route.fulfill({ json: job }))
  let looks = 0
  await page.route(`**/api/jobs/${job.id}`, route => route.fulfill({ json: ++looks < 2 ? { ...job, state: 'Running', progress: 40 } : { ...job, state: 'Completed', progress: 100 } }))
  await action.click()
  await expect(panel.getByTestId('new-angle-queued')).toContainText(`New angle queued for ${target.code}`)
  await expect(panel.getByTestId('new-angle-done')).toHaveText(`New angle ready: it is the current draft on ${target.code}, waiting for review.`)
  await expect(panel.getByTestId('new-angle-queued')).toHaveCount(0)
  expect(dispatched).toHaveLength(1)
  expect(prepared).toHaveLength(2)

  // A shot that changed since Framewright showed it is refused, and can be reloaded.
  await page.unroute(`**/api/shots/${target.id}/new-angle`)
  await page.route(`**/api/shots/${target.id}/new-angle`, route => route.fulfill({ status: 409, json: { error: `The shot changed from version ${target.version} to ${target.version + 1}. Refresh before preparing a manifest.` } }))
  await panel.getByRole('group', { name: 'Zoom' }).getByLabel('Wide').check()
  await action.click()
  await expect(panel.getByRole('alert')).toContainText('The shot changed')
  await panel.getByRole('button', { name: 'Reload the shots' }).click()
  await expect(panel.getByRole('button', { name: 'Reload the shots' })).toHaveCount(0)
  expect(dispatched).toHaveLength(1)
  verifyConsole()
})

test('a picture that is a shot\'s current frame offers that shot first', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page)
  const name = `new-angle-framed-${testInfo.project.name}`
  const imported = await page.request.post('/api/assets/images', {
    headers: { 'X-Storyboard-Studio': '1' }, multipart: { file: { name: `${name}.png`, mimeType: 'image/png', buffer: ownPicture(name) } },
  })
  expect(imported.ok()).toBe(true)
  const pictureId = (await imported.json() as { id: string }).id
  // The studio shows this picture as the second shot's current frame.
  const before = await (await page.request.get('/api/studio')).json() as { shots: { id: string; code: string }[] }
  const framed = before.shots[1]
  await page.route('**/api/studio', async route => {
    const response = await route.fetch()
    const studio = await response.json() as { shots: { id: string; currentAssetId?: string | null }[] }
    studio.shots = studio.shots.map(shot => shot.id === framed.id ? { ...shot, currentAssetId: pictureId } : shot)
    await route.fulfill({ response, json: studio })
  })
  await page.goto(`/assets/${pictureId}`)
  const select = page.getByTestId('new-angle-picture').getByLabel('Shot for the new angle draft')
  await expect(select).toHaveValue(framed.id)
  await expect(select.locator('option:checked')).toHaveText(new RegExp(`^${framed.code} · .* · this picture's shot$`))
  // Not the first shot in the list: the choice follows the picture, not the order.
  expect(before.shots[0].id).not.toBe(framed.id)
  await expect(page.getByTestId('new-angle-picture').getByTestId('new-angle-readiness')).toHaveAttribute('data-state', 'Protected')
  verifyConsole()
})

test('production setup has its own new angle switch, saved with the rest', async ({ page }) => {
  const verifyConsole = failOnConsoleErrors(page)
  let saved: Record<string, unknown> | undefined
  await page.route('**/api/setup/generation', async route => {
    if (route.request().method() !== 'PUT') return route.fallback()
    saved = route.request().postDataJSON()
    const current = await (await page.request.get('/api/setup/generation')).json()
    await route.fulfill({ json: { ...current, comfyUi: { ...current.comfyUi, newAngleEnabled: true } } })
  })
  await page.goto('/?setup=1')
  const settings = page.getByTestId('generation-settings')
  const toggle = settings.getByRole('switch', { name: /See pictures from a new angle with ComfyUI/ })
  await expect(toggle).toBeVisible()
  await expect(toggle).not.toBeChecked()
  await expect(settings).toContainText(`${lora} (Apache-2.0, 295 MB) in ComfyUI/models/loras`)
  await toggle.click()
  await expect(toggle).toBeChecked()
  // Turning it on is a change to save, on its own.
  const save = settings.getByRole('button', { name: /^Save/ })
  await expect(save).toBeEnabled()
  await save.click()
  await expect.poll(() => saved?.comfyUiNewAngleEnabled).toBe(true)
  expect(saved?.comfyUiCutoutEnabled).toBe(false)
  verifyConsole()
})
