import { expect, test, type Page } from '@playwright/test'

/**
 * B09, Follow blockout motion, in the real application. This test server
 * pins ComfyUI off, so Generate video first offers no such choice and lists
 * no such engine. The engine's readiness and the server's plan are then stood
 * in at the route, so the choice, what it says H3 would receive, and the one
 * packet it prepares can be seen without a GPU or a rendered take. The
 * backend tests prove the plan, the frozen packet, and what ComfyUI is sent.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
const engineId = 'comfyui-h3-blockout-motion'

function failOnConsoleErrors(page: Page, allowed: RegExp[] = []) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
}

async function restoreProject(page: Page, originalId: string, createdName: string) {
  await page.request.post(`/api/projects/${originalId}/activate`)
  const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
  const created = projects.find(project => project.name === createdName)
  if (created) await page.request.delete(`/api/projects/${created.id}?acceptRatifiedLoss=true`)
}

test('generate video offers to follow the blockout take only once it is on, says what H3 would get, and prepares only that packet', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page)
  const before = await (await page.request.get('/api/projects')).json() as ProjectRow[]
  const original = before.find(project => project.isActive)!
  const name = `Follow motion ${testInfo.project.name} ${Date.now()}`
  try {
    const created = await (await page.request.post('/api/projects', { data: {
      name, production: name, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
      framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1920, deliveryHeight: 1080,
    } })).json()
    await page.request.post(`/api/projects/${created.id}/activate`)
    await page.goto('/')
    // A real, decodable start draft, drawn and uploaded by the page itself.
    const imageId = await page.evaluate(async () => {
      const canvas = document.createElement('canvas'); canvas.width = 1280; canvas.height = 720
      const context = canvas.getContext('2d')!
      context.fillStyle = '#28405a'; context.fillRect(0, 0, 1280, 720)
      context.fillStyle = '#e0a050'; context.fillRect(560, 220, 160, 360)
      const blob = await new Promise<Blob>(resolve => canvas.toBlob(value => resolve(value!), 'image/png'))
      const form = new FormData(); form.append('file', blob, 'quay-draft.png')
      const response = await fetch('/api/assets/images', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
      return (await response.json()).id as string
    })
    const shot = await (await page.request.post('/api/shots', { data: {
      code: 'SH-090', title: 'Turn to the harbour', description: 'The pilot on the quay turns toward the harbour.', durationFrames: 48,
      camera: 'Slow push in', action: 'Turns toward the water.', referenceIds: [], constraints: [], initialImageAssetId: imageId,
    } })).json() as { id: string; code: string; version: number }
    await page.reload()
    await page.getByRole('button', { name: /Open SH-090,/ }).click()
    const generate = page.getByRole('button', { name: 'Generate video from this image' })
    const dialog = page.getByRole('dialog', { name: `Generate ${shot.code} video` })
    const engines = dialog.getByRole('radiogroup', { name: 'Video generation engine' })

    // The real server: the choice is off, so it is neither offered nor listed.
    await generate.click()
    await expect(dialog.getByRole('combobox', { name: 'Start frame' })).toBeVisible()
    await expect(engines.getByRole('radio').first()).toBeVisible()
    await expect(dialog.getByTestId('video-follow-motion')).toHaveCount(0)
    await expect(engines.getByRole('radio', { name: /follow blockout motion/ })).toHaveCount(0)
    await dialog.getByRole('button', { name: 'Cancel' }).click()
    await expect(dialog).toHaveCount(0)

    // Turned on: the engine's readiness and the server's plan stood in.
    const listed = await (await page.request.get('/api/generation/adapters')).json() as { id: string; name: string }[]
    expect(listed.map(engine => engine.id)).toContain(engineId)
    await page.route('**/api/generation/adapters', route => route.fulfill({ json: listed.map(engine => engine.id === engineId
      ? { ...engine, state: 'Ready', canDispatch: true, detail: 'H3 follows the blockout take.' } : engine) }))
    const plan = {
      enabled: true,
      take: { jobId: crypto.randomUUID(), assetId: crypto.randomUUID(), bindingId: crypto.randomUUID(), framesPerSecond: 24, frameCount: 48, seconds: 2 },
      reencode: false, referenceFrames: 48, framesRead: 39,
      pictures: [
        { tag: '<Picture 1>', name: 'Start frame', role: 'Start frame', assetId: imageId },
        { tag: '<Picture 2>', name: 'Pilot', role: 'Character', referenceId: 'pilot' },
        { tag: '<Picture 3>', name: 'Flight jacket', role: 'Wardrobe', referenceId: 'jacket' },
      ],
      textOnly: ['Painterly look'], refusal: null as string | null,
    }
    const asked: string[] = []
    await page.route(`**/api/shots/${shot.id}/blockout-motion*`, async route => {
      if (route.request().method() !== 'GET') return route.fallback()
      asked.push(route.request().url())
      await route.fulfill({ json: plan })
    })
    const writes: string[] = []
    page.on('request', request => { if (request.method() !== 'GET') writes.push(`${request.method()} ${new URL(request.url()).pathname}`) })

    await generate.click()
    const follow = dialog.getByTestId('video-follow-motion')
    const box = follow.getByRole('checkbox', { name: /Follow the animated blockout take/ })
    await expect(box).not.toBeChecked()
    await expect(dialog.getByRole('combobox', { name: 'End frame' })).toBeVisible()
    await expect(engines.getByRole('radio', { name: /follow blockout motion/ })).toHaveCount(0)
    expect(asked).toEqual([])

    await box.check()
    // The take, not an end frame, decides where the shot lands.
    await expect(dialog.getByRole('combobox', { name: 'End frame' })).toHaveCount(0)
    const told = follow.getByTestId('video-follow-plan')
    await expect(told).toContainText('48 frames at 24 fps · 2 s · H3 follows its first 39 frames (1.63 s)')
    await expect(told.getByRole('list', { name: 'Pictures H3 receives' }).getByRole('listitem')).toHaveText([
      '<Picture 1>Start frame', '<Picture 2>Pilot · Character', '<Picture 3>Flight jacket · Wardrobe',
    ])
    await expect(told).toContainText('As words only: Painterly look.')
    // Only the follow-motion engine is listed while following, and it is chosen.
    await expect(engines.getByRole('radio')).toHaveCount(1)
    await expect(engines.getByRole('radio', { name: /follow blockout motion/ })).toHaveAttribute('aria-checked', 'true')
    // The plan is read for the start frame the dialog will prepare from: the shot's current version.
    const versions = await (await page.request.get(`/api/shots/${shot.id}/candidates`)).json() as { id: string; isCurrent: boolean }[]
    const startCandidate = versions.find(item => item.isCurrent)!.id
    expect(asked.at(-1)).toContain(`startCandidateId=${startCandidate}`)
    // The choice sits inside the dialog at every size: nothing spills past it.
    expect(await follow.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true)
    expect((await box.boundingBox())!.width).toBeGreaterThanOrEqual(12)
    await follow.scrollIntoViewIfNeeded()
    await page.screenshot({ path: testInfo.outputPath('follow-blockout-motion.png') })
    expect(writes, 'Reading the plan saved something').toEqual([])

    // Prepare freezes the follow-motion packet only: no ordinary video packet
    // and no saved endpoints. Generate sends it to its own engine once.
    const manifest = { id: crypto.randomUUID(), manifestHash: 'b'.repeat(64), state: 'Prepared', shotId: shot.id, shotCode: shot.code, purpose: 'Video', videoQuality: 'Low' }
    const prepared: Record<string, unknown>[] = []
    await page.route(`**/api/shots/${shot.id}/blockout-motion`, async route => {
      if (route.request().method() !== 'POST') return route.fallback()
      prepared.push(route.request().postDataJSON())
      await route.fulfill({ json: manifest })
    })
    await page.route(`**/api/manifests/${manifest.id}/preflight*`, route => route.fulfill({ json: {
      manifestId: manifest.id, manifestHash: manifest.manifestHash, adapterId: engineId, ready: true, references: [], constraints: [],
      checks: [{ state: 'Pass', title: 'Prepared for this engine', detail: 'This video follows the blockout take.' }],
    } }))
    const dispatched: Record<string, unknown>[] = []
    await page.route(`**/api/manifests/${manifest.id}/dispatch`, async route => {
      dispatched.push(route.request().postDataJSON())
      await route.fulfill({ json: { id: crypto.randomUUID(), shotId: shot.id, shotCode: shot.code, kind: 'Video', state: 'Queued', progress: 0, phase: 'Frozen manifest queued', backend: 'ComfyUI H3', createdAt: new Date().toISOString(), adapterId: engineId, manifestId: manifest.id, attempt: 1 } })
    })
    await dialog.getByRole('button', { name: 'Review Low settings' }).click()
    await expect(dialog.locator('.video-manifest-proof')).toContainText("+ the blockout take's motion")
    expect(prepared).toEqual([{ expectedShotVersion: shot.version, motionBrief: expect.any(String), quality: 'Low', takeId: expect.any(String), firstFrameCandidateId: startCandidate }])
    expect(writes).toEqual([`POST /api/shots/${shot.id}/blockout-motion`])
    await dialog.getByRole('button', { name: 'Generate Low pass' }).click()
    await expect(dialog).toHaveCount(0)
    expect(dispatched).toEqual([{ expectedManifestHash: manifest.manifestHash, adapterId: engineId }])

    // A take H3 cannot follow says why, and nothing can be prepared.
    plan.refusal = 'The blockout take runs 1 seconds. H3 follows a reference video of 2 to 15 seconds; change the shot\'s length and render a new take.'
    plan.framesRead = 0
    await generate.click()
    await follow.getByRole('checkbox', { name: /Follow the animated blockout take/ }).check()
    await expect(follow.getByTestId('video-follow-plan')).toContainText('H3 follows a reference video of 2 to 15 seconds')
    await expect(follow.getByRole('list', { name: 'Pictures H3 receives' })).toHaveCount(0)
    await expect(dialog.getByRole('button', { name: 'Review Low settings' })).toBeDisabled()
    // Turning it off brings the end frame and the ordinary engines back.
    await follow.getByRole('checkbox', { name: /Follow the animated blockout take/ }).uncheck()
    await expect(dialog.getByRole('combobox', { name: 'End frame' })).toBeVisible()
    await expect(engines.getByRole('radio', { name: /follow blockout motion/ })).toHaveCount(0)
    await expect(dialog.getByRole('button', { name: 'Review Low settings' })).toBeEnabled()
    await dialog.getByRole('button', { name: 'Cancel' }).click()
    expect(prepared).toHaveLength(1)
    verifyConsole()
  } finally {
    await restoreProject(page, original.id, name)
  }
})

test('production setup has its own follow blockout motion switch, saved with the rest', async ({ page }) => {
  const verifyConsole = failOnConsoleErrors(page)
  let saved: Record<string, unknown> | undefined
  await page.route('**/api/setup/generation', async route => {
    if (route.request().method() !== 'PUT') return route.fallback()
    saved = route.request().postDataJSON()
    const current = await (await page.request.get('/api/setup/generation')).json()
    await route.fulfill({ json: { ...current, comfyUi: { ...current.comfyUi, blockoutMotionEnabled: true } } })
  })
  await page.goto('/?setup=1')
  const settings = page.getByTestId('generation-settings')
  const toggle = settings.getByRole('switch', { name: /Follow blockout motion with ComfyUI H3/ })
  await expect(toggle).toBeVisible()
  await expect(toggle).not.toBeChecked()
  await toggle.click()
  await expect(toggle).toBeChecked()
  const save = settings.getByRole('button', { name: /^Save/ })
  await expect(save).toBeEnabled()
  await save.click()
  await expect.poll(() => saved?.comfyUiBlockoutMotionEnabled).toBe(true)
  expect(saved?.comfyUiNewAngleEnabled).toBe(false)
  verifyConsole()
})
