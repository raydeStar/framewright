import { expect, test, type Page } from '@playwright/test'

/**
 * Blockout to finished frame (docs/goals/blockout-to-frame.md): a blocked-out
 * scene still becomes the spatial plan for a finished frame. Every journey
 * here runs without a browser agent.
 */

const headers = { 'X-Storyboard-Studio': '1' }
type Camera = { yaw: number; pitch: number; distance: number; target: number[]; fieldOfView: number }
type Scene = { id: string; name: string; version: number; camera: Camera; environment: unknown; instances: { id: string; name: string; position: number[]; rotation: number[]; scale: number[]; placeholder: unknown }[] }
type Contract = { bindingId: string; snapshotHash: string; contract: string; objects: { name: string; facing?: string; fullBody?: boolean; centreAcross: number }[] }

test('a scene still tells the shot inspector where each cast stand-in sits, and an older still keeps its words', async ({ page }, testInfo) => {
  // WebKit logs a request that a reload cancels as an access-control or load
  // failure; this journey reloads to reopen the scene, as the others do.
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = `${testInfo.project.name}-${Date.now().toString(36)}`
  await page.goto('/')
  const studio = await (await page.request.get('/api/studio')).json() as { shots: { id: string; code: string; version: number }[] }
  const shot = studio.shots[0]
  const pilot = await authority(page, `Blockout pilot ${label}`, 'Character')
  const jacket = await authority(page, `Blockout jacket ${label}`, 'Wardrobe')
  // The new authorities reach the workspace the way any reopen would.
  await page.reload()

  // Stage two cast people and a crate, placed exactly, then frame the shot
  // straight at them.
  const scene = await newScene(page)
  const person = { shape: 'Person', size: [0.5, 1.75, 0.3] }
  const staged = await saveScene(page, scene, [
    { name: 'Hero', position: [0, 0.875, 0], rotation: [0, 0, 0], placeholder: { ...person, pose: 'Pointing', identityMode: 'Exact character', characterReferenceId: pilot.id, wardrobeReferenceId: jacket.id } },
    { name: 'Passer-by', position: [1.5, 0.875, 0], rotation: [0, Math.PI / 2, 0], placeholder: { ...person, pose: 'Walking', identityMode: 'Anonymous' } },
    { name: 'Crate', position: [-1.5, 0.4, 0.5], rotation: [0, 0.4, 0], placeholder: { shape: 'Box', size: [0.8, 0.8, 0.8] } },
  ])
  // Both browsers share one journey server, so the shot may already hold
  // stills from an earlier run: a single still is named, several are a choice.
  const earlier = await shotStillCount(page, shot.id)
  const first = await renderStill(page, staged, shot.id)

  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  const panel = page.getByTestId('blockout-contract')
  const choice = panel.getByLabel('Scene still for the blocking contract')
  await expect(panel.getByRole('heading', { name: 'What the generator will be told' })).toBeVisible()
  if (earlier === 0) await expect(panel).toContainText(`From ${staged.name} · version ${staged.version}`)
  else await expect(choice).toHaveValue(first)
  const rows = panel.locator('.blockout-objects > li')
  await expect(rows).toHaveCount(3)
  await expect(rows.nth(0)).toContainText('Hero')
  await expect(rows.nth(0)).toContainText(`Person · pointing · facing front · ${pilot.name}, wearing ${jacket.name} · whole figure`)
  await expect(rows.nth(1)).toContainText('Person · walking · facing profile right · anonymous · whole figure')
  await expect(rows.nth(2)).toContainText('Block')
  // The words on screen are the service's words, exactly.
  const derived = await blocking(page, first)
  await panel.getByText('Exact words').click()
  const words = panel.getByLabel('Blocking contract text')
  await expect(words).toHaveText(derived.contract)
  expect(derived.contract).toContain(`preserve the exact identity from ${pilot.name}; use ${jacket.name} for clothing`)
  // On a tablet the inspector is a short drawer: the panel scrolls into it.
  const heading = panel.getByRole('heading', { name: 'What the generator will be told' })
  await heading.scrollIntoViewIfNeeded()
  await expect(heading).toBeInViewport()
  await page.screenshot({ path: testInfo.outputPath('blockout-contract-screen.png') })
  await rows.nth(0).scrollIntoViewIfNeeded()
  await expect(rows.nth(0)).toBeInViewport()
  await page.screenshot({ path: testInfo.outputPath('blockout-contract-objects.png') })
  await words.scrollIntoViewIfNeeded()
  await expect(words).toBeInViewport()
  await page.screenshot({ path: testInfo.outputPath('blockout-contract-words.png') })

  // Moving the hero and rendering again gives a new still. The panel follows
  // the newest, and the older still still says what it said.
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const moved = await saveScene(page, staged, staged.instances.map(item => item.name === 'Hero' ? { ...item, position: [-0.8, 0.875, 0] } : item))
  const second = await renderStill(page, moved, shot.id)
  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  await expect(choice).toHaveValue(second)
  await expect(choice.locator('option')).toHaveCount(earlier + 2)
  const newer = await blocking(page, second)
  expect(newer.objects[0].centreAcross).toBeLessThan(derived.objects[0].centreAcross)
  await panel.getByText('Exact words').click()
  await expect(words).toHaveText(newer.contract)
  await choice.selectOption(first)
  await expect(words).toHaveText(derived.contract)
  expect((await blocking(page, first)).contract).toBe(derived.contract)

  // Reading the contract made nothing: no job, manifest, or candidate.
  const jobCount = async () => ((await (await page.request.get('/api/studio')).json()) as { jobs: unknown[] }).jobs.length
  const jobs = await jobCount()
  const manifests = await (await page.request.get(`/api/shots/${shot.id}/manifests`)).json() as unknown[]
  const candidates = await (await page.request.get(`/api/shots/${shot.id}/candidates`)).json() as unknown[]
  await page.reload()
  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  await panel.getByText('Exact words').click()
  await expect(words).toHaveText(newer.contract)
  expect(await jobCount()).toBe(jobs)
  expect(await (await page.request.get(`/api/shots/${shot.id}/manifests`)).json()).toHaveLength(manifests.length)
  expect(await (await page.request.get(`/api/shots/${shot.id}/candidates`)).json()).toHaveLength(candidates.length)
  verifyConsole()
})

async function authority(page: Page, name: string, category: string) {
  const response = await page.request.post('/api/references', {
    headers,
    data: { name, category, description: `${name}, as approved.`, lockedConstraint: 'Keep it consistent.', accent: '#8ea6cc' },
  })
  expect(response.ok()).toBe(true)
  return await response.json() as { id: string; name: string }
}

async function newScene(page: Page) {
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const createdResponse = page.waitForResponse(response => response.url().endsWith('/api/scenes') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'New scene' }).click()
  const created = await (await createdResponse).json() as Scene
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(created.name)
  return created
}

/** Places the scene's objects exactly, then reopens it the way the artist would. */
async function saveScene(page: Page, scene: Scene, instances: { name: string; position: number[]; rotation: number[]; placeholder: unknown; id?: string }[]) {
  const response = await page.request.put(`/api/scenes/${scene.id}`, {
    headers,
    data: {
      expectedVersion: scene.version, name: scene.name, camera: scene.camera, environment: scene.environment,
      instances: instances.map(item => ({ id: item.id ?? crypto.randomUUID(), assetId: null, scale: [1, 1, 1], ...item })),
    },
  })
  expect(response.ok()).toBe(true)
  const saved = await response.json() as Scene
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(saved.name)
  await expect(page.getByTestId('scene-version')).toContainText(`Version ${saved.version}`)
  await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')
  return saved
}

/** Frames the shot straight at the stage and renders a still for review; returns the new still's id. */
async function renderStill(page: Page, scene: Scene, shotId: string) {
  const shotSetup = page.getByTestId('scene-shot')
  await shotSetup.getByLabel('Scene shot').selectOption(shotId)
  const set = async (field: string, value: string) => { await shotSetup.getByLabel(field, { exact: true }).fill(value); await shotSetup.getByLabel(field, { exact: true }).press('Tab') }
  await set('Shot camera yaw', '0')
  await set('Shot camera pitch', '0.15')
  await set('Shot camera distance', '6')
  await set('Shot camera target X', '0')
  await set('Shot camera target Y', '0.9')
  await set('Shot camera target Z', '0')
  await set('Shot camera field of view', '40')
  const before = await (await page.request.get(`/api/scenes/${scene.id}/shot-stills`)).json() as { id: string }[]
  await shotSetup.getByRole('button', { name: 'Render still for review' }).click()
  await expect(page.getByTestId('review-workspace')).toBeVisible()
  const after = await (await page.request.get(`/api/scenes/${scene.id}/shot-stills`)).json() as { id: string; sceneVersion: number; camera: Camera }[]
  expect(after).toHaveLength(before.length + 1)
  expect(after[0].sceneVersion).toBe(scene.version)
  expect(after[0].camera.distance).toBeCloseTo(6, 5)
  return after[0].id
}

async function shotStillCount(page: Page, shotId: string) {
  const response = await page.request.get(`/api/shots/${shotId}/scene-stills`)
  expect(response.ok()).toBe(true)
  return (await response.json() as unknown[]).length
}

async function blocking(page: Page, bindingId: string) {
  const response = await page.request.get(`/api/scene-stills/${bindingId}/blocking`)
  expect(response.ok()).toBe(true)
  return await response.json() as Contract
}

function failOnConsoleErrors(page: Page, allowed: RegExp[] = []) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
}
