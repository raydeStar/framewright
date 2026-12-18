import { expect, test, type Page } from '@playwright/test'
import { crc32, deflateSync } from 'node:zlib'
import { refusedByNavigation } from './navigationRefusals'

/**
 * B09, Follow blockout motion, in the real application. This test server
 * pins ComfyUI off, so Generate video first offers no such choice and lists
 * no such engine. The engine's readiness and the server's plan are then stood
 * in at the route, so the choice, what it says H3 would receive, and the one
 * packet it prepares can be seen without a GPU or a rendered take. Since V01
 * the plan is the server's destination plans, stood in the same way; V01's
 * own journey reads them from a real take. B10: a reviewed take, stood in the
 * same way, is promoted to Max on the engine that made it. The backend tests
 * prove the plan, the frozen packet, the Max packet, and what ComfyUI is sent.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
const engineId = 'comfyui-h3-blockout-motion'

function failOnConsoleErrors(page: Page, allowed: RegExp[] = []) {
  const errors: string[] = []
  // Opening the shot again comes while a queued take keeps the page polling,
  // and WebKit refuses a poll the outgoing page starts. Only that is let by.
  const refused = refusedByNavigation(page)
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => { if (!refused(error)) errors.push(error.message) })
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
}

/** A real, decodable 1280 × 720 PNG: a figure standing on the quay. */
function quayDraftPng() {
  const [width, height] = [1280, 720]
  const rows = Buffer.alloc((width * 3 + 1) * height)
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const figure = x >= 560 && x < 720 && y >= 220 && y < 580
      rows.set(figure ? [0xe0, 0xa0, 0x50] : [0x28, 0x40, 0x5a], y * (width * 3 + 1) + 1 + x * 3)
    }
  }
  const chunk = (type: string, data: Buffer) => {
    const body = Buffer.concat([Buffer.from(type, 'ascii'), data])
    const framed = Buffer.alloc(body.length + 8)
    framed.writeUInt32BE(data.length, 0); body.copy(framed, 4); framed.writeUInt32BE(crc32(body), body.length + 4)
    return framed
  }
  const header = Buffer.alloc(13)
  header.writeUInt32BE(width, 0); header.writeUInt32BE(height, 4); header[8] = 8; header[9] = 2
  return Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header), chunk('IDAT', deflateSync(rows)), chunk('IEND', Buffer.alloc(0))])
}

/** A new active project with one shot whose current picture is a real, decodable start draft. */
async function createShotProject(page: Page, name: string) {
  const created = await (await page.request.post('/api/projects', { data: {
    name, production: name, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1920, deliveryHeight: 1080,
  } })).json()
  await page.request.post(`/api/projects/${created.id}/activate`)
  // Made without opening the studio, so the journey opens it once, on a
  // project already holding the shot. Opening it here and again straight
  // after left WebKit refusing what the first page was still starting.
  const uploaded = await page.request.post('/api/assets/images', { headers: { 'X-Storyboard-Studio': '1' },
    multipart: { file: { name: 'quay-draft.png', mimeType: 'image/png', buffer: quayDraftPng() } } })
  expect(uploaded.ok()).toBe(true)
  const imageId = (await uploaded.json()).id as string
  const shot = await (await page.request.post('/api/shots', { data: {
    code: 'SH-090', title: 'Turn to the harbour', description: 'The pilot on the quay turns toward the harbour.', durationFrames: 48,
    camera: 'Slow push in', action: 'Turns toward the water.', referenceIds: [], constraints: [], initialImageAssetId: imageId,
  } })).json() as { id: string; code: string; version: number }
  return { shot, imageId }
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
    const { shot } = await createShotProject(page, name)
    await page.goto('/')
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
    const takeJobId = crypto.randomUUID()
    const h3Plan = {
      profileId: engineId, name: 'MiniMax H3 · follow this performance', shortName: 'H3', model: 'H3', locality: 'Local', status: 'Ready', remedy: null as string | null,
      followsPerformance: true, canPrepare: true, prepareNote: null, intentDigest: 'i'.repeat(64), profileDigest: 'p'.repeat(64), planDigest: 'd'.repeat(64),
      guideHash: 'a'.repeat(64), guideFrames: 48, guideFramesRead: 39, unreadGuideFrames: 9, transformation: null,
      nativeWidth: 864, nativeHeight: 480, framesPerSecond: 24, outputFrames: 56, outputSeconds: 2.333, deliveryFrames: 48, deliveryWidth: 1920, deliveryHeight: 1080,
      deliveryConversion: 'A Low proxy at 864 × 480.', exposure: 'Stays on this computer: the local ComfyUI reads the guide and pictures.', approvals: [],
      sends: [
        { role: 'start', kind: 'image', name: 'Start frame', tag: '<Picture 1>', contentHash: 'b'.repeat(64), silent: false },
        { role: 'cast', kind: 'image', name: 'Pilot', tag: '<Picture 2>', contentHash: 'c'.repeat(64), silent: false },
        { role: 'cast', kind: 'image', name: 'Flight jacket', tag: '<Picture 3>', contentHash: 'e'.repeat(64), silent: false },
        { role: 'guide', kind: 'video', name: 'Blockout take · 48 frames at 24 fps', tag: '<Video 1>', contentHash: 'a'.repeat(64), silent: true },
      ] as unknown[],
      wordsOnly: ['Painterly look'], unsupported: ['No end frame: the take decides where the shot lands.'], seed: true, estimatedUsdCents: 0, pricingDate: null, retention: null, adapterId: engineId,
    }
    const plans = {
      shotId: shot.id, shotVersion: shot.version, intentDigest: 'i'.repeat(64), guidePinned: false, choice: null, refusal: null as string | null,
      guide: { renderJobId: takeJobId, assetId: crypto.randomUUID(), contentHash: 'a'.repeat(64), bindingId: crypto.randomUUID(), sceneVersion: 2, bindingShotVersion: 2, framesPerSecond: 24, frameCount: 48, seconds: 2, pinned: false, newest: true },
      takes: [] as unknown[],
      plans: [h3Plan, { ...h3Plan, profileId: 'comfyui-h3-video', name: 'MiniMax H3 · from stills', shortName: 'H3 from stills', status: 'Unavailable', followsPerformance: false, canPrepare: false,
        remedy: 'This destination accepts still images only, so it cannot follow a performance. Explore from a still is a separate action with its own brief.', sends: [], wordsOnly: [], adapterId: 'comfyui-h3-video' }],
    }
    plans.takes = [plans.guide]
    const asked: string[] = []
    await page.route(`**/api/shots/${shot.id}/video-plans*`, async route => {
      asked.push(route.request().url())
      await route.fulfill({ json: plans })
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
    await expect(told.getByRole('list', { name: 'What H3 receives' }).getByRole('listitem')).toHaveText([
      '<Picture 1>Start frame', '<Picture 2>Pilot', '<Picture 3>Flight jacket', '<Video 1>Blockout take · 48 frames at 24 fps · silent',
    ])
    await expect(told).toContainText('As words only: Painterly look.')
    // While following, the destinations replace the engine list, and the follow-motion engine is chosen.
    await expect(engines).toHaveCount(0)
    const destinations = told.getByRole('radiogroup', { name: 'Video destination' })
    await expect(destinations.getByRole('radio')).toHaveCount(2)
    await expect(destinations.getByRole('radio', { name: /follow this performance/ })).toHaveAttribute('aria-checked', 'true')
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
    // V01a: after Review the dialog reads the frozen packet's H3 diagnostics, offline and read-only.
    const diagnosed: string[] = []
    await page.route(`**/api/shots/${shot.id}/video-manifests/${manifest.id}/h3-diagnostics`, async route => {
      diagnosed.push(route.request().method())
      await route.fulfill({ json: {
        manifestId: manifest.id, schemaVersion: 4, adapterId: engineId, framesRead: 107, unreadFrames: 13, referenceFrames: 120, outputFrames: 124, holdFramesForFullRead: 4,
        coverage: 'H3 reads guide frames 0 to 106 (4.458 s) and never sees the last 13, from 4.458 s on.', promptTags: ['<Video 1>', '<Picture 1>'], media: [],
        workflowSha256: null, checks: [{ name: 'Packet hash', passed: true, detail: 'Matches.' }, { name: 'Frames read', passed: true, detail: '107 of 120.' }], providerCallMade: false,
      } })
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
    await expect(dialog.getByTestId('h3-diagnostics')).toContainText('H3 reads 107 of 120 guide frames · every check passed')
    expect(diagnosed).toEqual(['GET'])
    expect(prepared).toEqual([{ expectedShotVersion: shot.version, motionBrief: expect.any(String), quality: 'Low', takeId: expect.any(String), firstFrameCandidateId: startCandidate, guideRenderJobId: takeJobId, planDigest: 'd'.repeat(64) }])
    expect(writes).toEqual([`POST /api/shots/${shot.id}/blockout-motion`])
    await dialog.getByRole('button', { name: 'Generate Low pass' }).click()
    await expect(dialog).toHaveCount(0)
    expect(dispatched).toEqual([{ expectedManifestHash: manifest.manifestHash, adapterId: engineId }])

    // A take H3 cannot follow says why, and nothing can be prepared.
    plans.refusal = 'The blockout take runs 1 seconds. H3 follows a reference video of 2 to 15 seconds; change the shot\'s length and render a new take.'
    Object.assign(h3Plan, { status: 'Unavailable', remedy: plans.refusal, canPrepare: false, guideFrames: 0, guideFramesRead: 0, unreadGuideFrames: 0, sends: [] })
    await generate.click()
    await follow.getByRole('checkbox', { name: /Follow the animated blockout take/ }).check()
    await expect(follow.getByTestId('video-follow-plan')).toContainText('H3 follows a reference video of 2 to 15 seconds')
    await expect(follow.getByRole('list', { name: 'What H3 receives' })).toHaveCount(0)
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

test('promoting a reviewed take asks the engine that made it for Max: the follow-motion engine for a follow take', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page)
  const before = await (await page.request.get('/api/projects')).json() as ProjectRow[]
  const original = before.find(project => project.isActive)!
  const name = `Follow motion Max ${testInfo.project.name} ${Date.now()}`
  try {
    const { shot } = await createShotProject(page, name)
    // A reviewed High take of this shot, stood in at the route: no GPU, no render.
    const take = {
      id: crypto.randomUUID(), shotId: shot.id, shotCode: shot.code, kind: 'Video', state: 'Completed', progress: 100, phase: 'Imported',
      backend: 'ComfyUI H3', createdAt: new Date().toISOString(), completedAt: new Date().toISOString(), manifestId: crypto.randomUUID(),
      adapterId: engineId, outputAssetId: crypto.randomUUID(), outputAssetUrl: '/stand-in/reviewed-take.mp4', attempt: 1, workType: 'Shot',
    }
    await page.route('**/stand-in/reviewed-take.mp4', route => route.fulfill({ status: 200, contentType: 'video/mp4', body: '' }))
    await page.route('**/api/studio', async route => {
      if (route.request().method() !== 'GET') return route.fallback()
      const response = await route.fetch()
      const snapshot = await response.json() as { shots: { id: string }[]; jobs: unknown[] }
      await route.fulfill({ response, json: { ...snapshot, shots: snapshot.shots.map(item => item.id === shot.id ? { ...item, stage: 'Video' } : item), jobs: [take, ...snapshot.jobs] } })
    })
    await page.route(`**/api/shots/${shot.id}/manifests`, route => route.fulfill({ json: [
      { id: take.manifestId, manifestHash: 'c'.repeat(64), state: 'Completed', shotId: shot.id, shotCode: shot.code, purpose: 'Video', videoQuality: 'High' },
    ] }))
    const asked: Record<string, unknown>[] = []
    await page.route(`**/api/shots/${shot.id}/video-jobs/*/promote`, async route => {
      asked.push({ path: new URL(route.request().url()).pathname, ...route.request().postDataJSON() })
      await route.fulfill({ status: 202, json: { ...take, id: crypto.randomUUID(), state: 'Queued', progress: 0, phase: 'Frozen manifest queued', completedAt: undefined, outputAssetId: undefined, outputAssetUrl: undefined } })
    })
    const promoteTo = async () => {
      await page.goto('/')
      await page.getByRole('button', { name: /Open SH-090,/ }).click()
      const promote = page.getByRole('button', { name: 'Promote High take to Max' })
      await expect(promote).toBeEnabled()
      await promote.click()
      await expect.poll(() => asked.length).toBeGreaterThan(0)
      return asked.splice(0)
    }

    // The take followed the blockout: only its own engine renders it again with that take.
    expect(await promoteTo()).toEqual([{ path: `/api/shots/${shot.id}/video-jobs/${take.id}/promote`, expectedShotVersion: shot.version, adapterId: engineId }])
    await page.screenshot({ path: testInfo.outputPath('promote-follow-take.png') })
    // An ordinary take still goes to the ordinary H3 engine.
    take.adapterId = 'comfyui-h3-video'
    expect(await promoteTo()).toEqual([{ path: `/api/shots/${shot.id}/video-jobs/${take.id}/promote`, expectedShotVersion: shot.version, adapterId: 'comfyui-h3-video' }])
    verifyConsole()
  } finally {
    // The queued take keeps the page polling the snapshot, so a stand-in may
    // still be reading one when the test ends. Closing the page under it
    // disposes the response it is reading; let it finish first.
    await page.unrouteAll({ behavior: 'wait' })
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
