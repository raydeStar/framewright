import { expect, test, type Page } from '@playwright/test'

/**
 * V01 · pick a pinned guide and see read-only plans for local H3, Meta Muse
 * Video 2 and an image-only destination in the same video panel, in the real
 * application. HALL-010 is built through the ordinary routes: a start draft,
 * an approved scene still, and two animated takes whose frames the page draws
 * and the server encodes with the FFmpeg it would use for any take. Nothing
 * is prepared, uploaded or queued. The backend suite proves the plans, the
 * refusals, a restart, a package and an old database without a browser.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type PlanRow = { profileId: string; intentDigest: string; guideHash?: string | null; planDigest: string; status: string; followsPerformance: boolean }
type PlansRow = { intentDigest: string; guide?: { renderJobId: string; contentHash: string } | null; guidePinned: boolean; plans: PlanRow[] }
const H3 = 'comfyui-h3-blockout-motion'
const MUSE = 'meta-muse-video-2'
const STILLS = 'comfyui-h3-video'
const local = { 'X-Storyboard-Studio': '1' }

function failOnConsoleErrors(page: Page) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => expect(errors, `Browser errors: ${errors.join('\n')}`).toEqual([])
}

/** Draws a picture in the page and adds it to the library, as an import would. */
async function uploadImage(page: Page, name: string, color: string) {
  return page.evaluate(async ({ name, color }) => {
    const canvas = document.createElement('canvas'); canvas.width = 1280; canvas.height = 720
    const context = canvas.getContext('2d')!
    context.fillStyle = color; context.fillRect(0, 0, 1280, 720)
    context.fillStyle = '#e8d8b0'; context.fillRect(520, 180, 180, 400)
    const blob = await new Promise<Blob>(resolve => canvas.toBlob(value => resolve(value!), 'image/png'))
    const form = new FormData(); form.append('file', blob, name)
    const response = await fetch('/api/assets/images', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
    return (await response.json()).id as string
  }, { name, color })
}

/** A new active project with HALL-010: a start draft, an actor with a picture, and a scene where a knocker swings. */
async function createHall(page: Page, name: string) {
  const created = await (await page.request.post('/api/projects', { data: {
    name, production: name, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1920, deliveryHeight: 1080,
  } })).json()
  await page.request.post(`/api/projects/${created.id}/activate`)
  await page.goto('/')
  const draft = await uploadImage(page, 'hall-010-start-draft.png', '#3a2f28')
  const actorPicture = await uploadImage(page, 'actor.png', '#2c4058')
  const actor = await (await page.request.post('/api/references', { data: {
    name: 'Actor', category: 'Character', description: 'Actor, as approved.', lockedConstraint: 'Keep the actor consistent.', accent: '#8ea6cc', imageAssetId: actorPicture,
  } })).json() as { id: string }
  const shot = await (await page.request.post('/api/shots', { data: {
    code: 'HALL-010', title: 'A noise behind the door', description: 'The character means to enter. A knock changes their mind.', durationFrames: 120,
    camera: 'Locked three-quarter shot', action: 'Reach, pause at the knock, withdraw.', referenceIds: [], constraints: ['The door stays closed.'], initialImageAssetId: draft,
  } })).json() as { id: string; code: string; version: number }
  const versions = await (await page.request.get(`/api/shots/${shot.id}/candidates`)).json() as { id: string; assetId?: string }[]
  const startCandidateId = versions.find(item => item.assetId === draft)!.id
  const scene = await (await page.request.post('/api/scenes', { data: { name: 'Hall' } })).json() as { id: string }
  const opened = await (await page.request.get(`/api/scenes/${scene.id}`)).json()
  const saved = await page.request.put(`/api/scenes/${scene.id}`, { data: {
    expectedVersion: opened.version, name: 'Hall', camera: opened.camera, environment: opened.environment,
    instances: [
      { id: crypto.randomUUID(), assetId: null, name: 'Actor', position: [0, 0.875, 0], rotation: [0, 0, 0], scale: [1, 1, 1],
        placeholder: { shape: 'Person', size: [0.5, 1.75, 0.3], pose: 'Walking', identityMode: 'Exact character', characterReferenceId: actor.id } },
      { id: crypto.randomUUID(), assetId: null, name: 'Knocker', position: [0.9, 1.5, -0.3], rotation: [0, 0, 0], scale: [1, 1, 1],
        placeholder: { shape: 'Box', size: [0.05, 0.12, 0.03] }, motion: { pivot: [0.9, 1.56, -0.3], axis: 'X', fromRadians: 0, toRadians: 0.4, seconds: 2, pingPong: true } },
    ],
  } })
  expect(saved.ok(), await saved.text()).toBe(true)
  return { shot, startCandidateId, sceneId: scene.id }
}

/**
 * The artist renders the shot's blockout still, approves it, then renders its
 * animated take frame by frame. Each variant draws different frames, so two
 * takes are two different videos. Null when the server has no FFmpeg to encode it.
 */
async function renderTake(page: Page, sceneId: string, shotId: string, variant: number) {
  const studio = await (await page.request.get('/api/studio')).json() as { project: { deliveryWidth: number; deliveryHeight: number }; shots: { id: string; version: number }[] }
  const shot = studio.shots.find(item => item.id === shotId)!
  const scene = await (await page.request.get(`/api/scenes/${sceneId}`)).json()
  const binding = await page.evaluate(async ({ sceneId, shotId, sceneVersion, shotVersion, camera, width, height }) => {
    const canvas = document.createElement('canvas'); canvas.width = width; canvas.height = height
    const context = canvas.getContext('2d')!
    context.fillStyle = '#777'; context.fillRect(0, 0, width, height)
    const blob = await new Promise<Blob>(resolve => canvas.toBlob(value => resolve(value!), 'image/png'))
    const form = new FormData()
    form.append('file', blob, 'blocking-still.png'); form.append('shotId', shotId)
    form.append('expectedSceneVersion', String(sceneVersion)); form.append('expectedShotVersion', String(shotVersion))
    form.append('startTime', '0'); form.append('endTime', '5'); form.append('stillTime', '0'); form.append('camera', JSON.stringify(camera))
    const response = await fetch(`/api/scenes/${sceneId}/shot-stills`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
    return { status: response.status, body: await response.json() as { id: string; shotVersion: number } }
  }, { sceneId, shotId, sceneVersion: scene.version, shotVersion: shot.version, camera: scene.camera, width: studio.project.deliveryWidth, height: studio.project.deliveryHeight })
  expect(binding.status, JSON.stringify(binding.body)).toBe(200)
  const ratified = await page.request.post(`/api/shots/${shotId}/ratify`, { data: { expectedVersion: binding.body.shotVersion, reason: 'The blockout still is the approved staging.' } })
  expect(ratified.ok(), await ratified.text()).toBe(true)
  const prepared = await page.request.post(`/api/scenes/${sceneId}/shot-renders`, { data: { bindingId: binding.body.id } })
  if (prepared.status() === 503) return null
  expect(prepared.ok(), await prepared.text()).toBe(true)
  const render = await prepared.json() as { jobId: string; width: number; height: number; frameCount: number }
  expect(render.frameCount).toBe(120)
  const uploaded = await page.evaluate(async ({ jobId, width, height, frames, variant }) => {
    const canvas = document.createElement('canvas'); canvas.width = width; canvas.height = height
    const context = canvas.getContext('2d')!
    for (let index = 0; index < frames; index++) {
      context.fillStyle = '#6f6f6f'; context.fillRect(0, 0, width, height)
      context.fillStyle = '#b0b0b0'; context.fillRect(Math.round(width * (0.6 - variant * 0.2)), Math.round(height * 0.3 + index), Math.round(width * 0.03), Math.round(height * 0.08))
      const blob = await new Promise<Blob>(resolve => canvas.toBlob(value => resolve(value!), 'image/png'))
      const form = new FormData(); form.append('file', blob, `frame-${String(index).padStart(6, '0')}.png`)
      const response = await fetch(`/api/scene-renders/${jobId}/frames/${index}`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
      if (!response.ok) return `frame ${index}: ${response.status} ${await response.text()}`
    }
    return 'ok'
  }, { jobId: render.jobId, width: render.width, height: render.height, frames: render.frameCount, variant })
  expect(uploaded).toBe('ok')
  const complete = await page.request.post(`/api/scene-renders/${render.jobId}/complete`)
  expect(complete.ok(), await complete.text()).toBe(true)
  const completed = await complete.json() as { jobId: string; state: string }
  expect(completed.state).toBe('Completed')
  return { jobId: completed.jobId, bindingId: binding.body.id }
}

// Put the shared server back however the journey ends. After hooks get their own time, so a
// journey that runs out of time still restores the setup the following tests expect.
let restore: (() => Promise<void>) | undefined
test.afterEach(async () => {
  const pending = restore
  restore = undefined
  await pending?.()
})

test('a pinned take plans H3, Muse and an image-only destination in one panel, and the choice reopens as it was saved', async ({ page }, testInfo) => {
  test.setTimeout(240_000)
  const verifyConsole = failOnConsoleErrors(page)
  const before = await (await page.request.get('/api/projects')).json() as ProjectRow[]
  const original = before.find(project => project.isActive)!
  const setupBefore = await (await page.request.get('/api/setup/generation')).json()
  const setup = (followMotion: boolean) => page.request.put('/api/setup/generation', { headers: local, data: {
    comfyUiEndpoint: setupBefore.comfyUi.endpoint, comfyUiImagesEnabled: setupBefore.comfyUi.imagesEnabled,
    comfyUiVideoEnabled: setupBefore.comfyUi.videoEnabled, codexOneClickImages: setupBefore.codex.oneClickImages,
    comfyUiBlockoutMotionEnabled: followMotion,
  } })
  const name = `V01 ${testInfo.project.name} ${Date.now()}`
  restore = async () => {
    await setup(Boolean(setupBefore.comfyUi.blockoutMotionEnabled))
    await page.request.post(`/api/projects/${original.id}/activate`)
    const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
    const created = projects.find(project => project.name === name)
    if (created) await page.request.delete(`/api/projects/${created.id}?acceptRatifiedLoss=true`)
  }
  {
    const hall = await createHall(page, name)
    // The artist turns Follow blockout motion on in Production setup; it is put back afterwards.
    expect((await setup(true)).ok()).toBe(true)
    const reviewed = await renderTake(page, hall.sceneId, hall.shot.id, 0)
    test.skip(reviewed === null, 'The test server has no FFmpeg, so it cannot encode a real blockout take. Recorded as not run.')
    const decoy = (await renderTake(page, hall.sceneId, hall.shot.id, 1))!
    const shotNow = (await (await page.request.get('/api/studio')).json() as { shots: { id: string; version: number }[]; jobs: { shotId: string }[] })
    const version = shotNow.shots.find(item => item.id === hall.shot.id)!.version
    const reviewedHash = (await (await page.request.get(`/api/shots/${hall.shot.id}/video-plans?expectedShotVersion=${version}&renderJobId=${reviewed!.jobId}`)).json() as PlansRow).guide!.contentHash
    const decoyHash = (await (await page.request.get(`/api/shots/${hall.shot.id}/video-plans?expectedShotVersion=${version}&renderJobId=${decoy.jobId}`)).json() as PlansRow).guide!.contentHash
    // The decoy is a different video, not the same bytes under another job.
    expect(decoyHash).not.toBe(reviewedHash)
    const jobsBefore = shotNow.jobs.filter(job => job.shotId === hall.shot.id).length
    const manifestsBefore = (await (await page.request.get(`/api/shots/${hall.shot.id}/manifests`)).json() as unknown[]).length

    await page.reload()
    const origin = new URL(page.url()).origin
    const writes: string[] = []
    const foreign: string[] = []
    page.on('request', request => {
      const url = new URL(request.url())
      if (url.protocol.startsWith('http') && url.origin !== origin) foreign.push(request.url())
      if (request.method() !== 'GET') writes.push(`${request.method()} ${url.pathname}`)
    })
    const plansSeen: PlansRow[] = []
    page.on('response', async response => {
      if (response.url().includes(`/api/shots/${hall.shot.id}/video-plans`) && response.ok()) plansSeen.push(await response.json() as PlansRow)
    })

    await page.getByRole('button', { name: /Open HALL-010,/ }).click()
    // A rendered take becomes the shot's video for review, so the way back to the video panel is "Generate another pass".
    const generate = page.getByRole('button', { name: 'Generate another pass' })
    await expect(generate).toBeVisible({ timeout: 15_000 })
    const dialog = page.getByRole('dialog', { name: 'Generate HALL-010 video' })
    const follow = dialog.getByTestId('video-follow-motion')
    const followBox = follow.getByRole('checkbox', { name: /Follow the animated blockout take/ })
    const panel = follow.getByTestId('video-follow-plan')
    const guidePicker = panel.getByRole('combobox', { name: 'Performance guide' })
    const destinations = panel.getByRole('radiogroup', { name: 'Video destination' })
    const plan = panel.getByTestId('video-plan')
    const review = dialog.getByRole('button', { name: 'Review Low settings' })
    // Picture 1 is the finished start draft, never the grey still the take came from.
    const startOnDraft = async () => {
      const start = dialog.getByRole('combobox', { name: 'Start frame' })
      await expect(start.locator(`option[value="${hall.startCandidateId}"]`)).toHaveCount(1)
      await start.selectOption(hall.startCandidateId)
      await expect(start).toHaveValue(hall.startCandidateId)
    }

    await generate.click()
    await startOnDraft()
    await expect(followBox).not.toBeChecked()
    await followBox.check()
    // Nothing is pinned yet, so the newest take (the decoy) is shown, and says so.
    await expect(guidePicker).toHaveValue(decoy.jobId)
    await expect(panel.getByTestId('video-guide-state')).toContainText('Not pinned yet: the newest take is shown')
    await expect(guidePicker.locator('option')).toHaveCount(2)
    // The artist picks the take they reviewed.
    await guidePicker.selectOption(reviewed!.jobId)
    await expect(guidePicker).toHaveValue(reviewed!.jobId)
    await expect(destinations.getByRole('radio')).toHaveCount(3)
    await expect(destinations.getByRole('radio', { name: /follow this performance.*Ready/ })).toHaveAttribute('aria-checked', 'true')
    await expect(destinations.getByRole('radio', { name: /Muse Video 2.*Needs decision · planning only/ })).toBeVisible()
    await expect(destinations.getByRole('radio', { name: /from stills.*Unavailable/ })).toBeVisible()
    await expect(plan).toHaveAttribute('data-profile', H3)
    await expect(plan).toContainText('120 frames at 24 fps · 5 s · H3 follows its first 107 frames (4.46 s)')
    await expect(plan).toContainText('Guide frames 107–119 (13) are not followed.')
    await expect(plan.getByRole('list', { name: 'What H3 receives' }).getByRole('listitem')).toHaveText([
      '<Picture 1>Start frame', '<Picture 2>Actor', '<Video 1>Blockout take · 120 frames at 24 fps · silent',
    ])
    await expect(plan).toContainText('Stays on this computer')
    await expect(plan).toContainText('No charge: it runs on this computer.')
    await expect(review).toBeEnabled()
    expect(await panel.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBe(true)
    await panel.scrollIntoViewIfNeeded()
    await page.screenshot({ path: testInfo.outputPath('v01-h3-plan.png') })

    // Muse Video 2, chosen from the keyboard: remote, planning only, with its decisions spelled out.
    await destinations.getByRole('radio', { name: /Muse Video 2/ }).focus()
    await page.keyboard.press('Enter')
    await expect(destinations.getByRole('radio', { name: /Muse Video 2/ })).toHaveAttribute('aria-checked', 'true')
    await expect(plan).toHaveAttribute('data-profile', MUSE)
    await expect(plan).toContainText('120 frames at 24 fps · 5 s · Muse Video 2 follows all 120 frames')
    await expect(plan).toContainText('1280 × 720 at 24 fps · 120 frames')
    await expect(plan).toContainText('scaled 1.5× to the 1920 × 1080 delivery canvas')
    await expect(plan).toContainText('Would upload media to Meta. Results expire after 30 days')
    await expect(plan).toContainText('About $0.80 an attempt (prices as of 2026-12-17)')
    await expect(plan.getByRole('list', { name: 'What Muse Video 2 receives' }).getByRole('listitem')).toHaveText([
      'Guide' + 'Blockout take · 120 frames at 24 fps · silent', 'LookStart frame', 'CastActor',
    ])
    await expect(plan.getByRole('list', { name: 'Decisions before it could run' }).getByRole('listitem')).toHaveCount(2)
    await expect(plan).toContainText('Planning only')
    await expect(review).toBeDisabled()

    // The image-only destination explains the gap and offers the separate action instead.
    await destinations.getByRole('radio', { name: /from stills/ }).click()
    await expect(plan).toContainText('accepts still images only, so it cannot follow a performance')
    await expect(plan.getByRole('button', { name: 'Explore from a still' })).toBeVisible()
    await expect(panel.getByRole('button', { name: 'Save choice' })).toHaveCount(0)
    await expect(review).toBeDisabled()
    await page.screenshot({ path: testInfo.outputPath('v01-image-only.png') })

    // Every plan read from the reviewed take shares its source and intent; only each destination's own plan differs.
    const readFromReviewed = plansSeen.filter(row => row.guide?.renderJobId === reviewed!.jobId)
    expect(readFromReviewed.length).toBeGreaterThan(0)
    for (const row of readFromReviewed) {
      expect(row.plans.every(item => item.intentDigest === row.intentDigest)).toBe(true)
      expect(row.plans.filter(item => item.followsPerformance).map(item => item.guideHash)).toEqual([reviewedHash, reviewedHash])
      expect(new Set(row.plans.map(item => item.planDigest)).size).toBe(3)
    }
    expect(writes, 'Reading the plans saved something').toEqual([])

    // Save Muse with the reviewed take: the take is pinned, nothing else is written.
    await destinations.getByRole('radio', { name: /Muse Video 2/ }).click()
    await panel.getByRole('button', { name: 'Save choice' }).click()
    await expect(panel.getByRole('button', { name: 'Choice saved' })).toBeDisabled()
    await expect(panel.getByTestId('video-guide-state')).toContainText('Pinned')
    await expect(guidePicker.locator('option:checked')).toContainText('pinned')
    expect(writes).toEqual([`PUT /api/shots/${hall.shot.id}/video-choice`])
    await panel.scrollIntoViewIfNeeded()
    await page.screenshot({ path: testInfo.outputPath('v01-muse-saved.png') })

    // Close and reopen: following the pinned take, on Muse, already saved.
    await dialog.getByRole('button', { name: 'Cancel' }).click()
    await expect(dialog).toHaveCount(0)
    const reopenAndCheck = async () => {
      await generate.click()
      await expect(followBox).toBeChecked()
      await startOnDraft()
      await expect(guidePicker).toHaveValue(reviewed!.jobId)
      await expect(destinations.getByRole('radio', { name: /Muse Video 2/ })).toHaveAttribute('aria-checked', 'true')
      await expect(panel.getByTestId('video-guide-state')).toContainText('Pinned')
      await expect(panel.getByRole('button', { name: 'Choice saved' })).toBeDisabled()
    }
    await reopenAndCheck()
    await dialog.getByRole('button', { name: 'Cancel' }).click()
    // And after the page itself reloads.
    await page.reload()
    // The studio reopens the shot it was showing; from the board, open it again.
    const opener = page.getByRole('button', { name: /Open HALL-010,/ })
    await expect(generate.or(opener).first()).toBeVisible({ timeout: 15_000 })
    if (!await generate.isVisible()) await opener.click()
    await expect(generate).toBeVisible({ timeout: 15_000 })
    await reopenAndCheck()
    await page.screenshot({ path: testInfo.outputPath('v01-reopened.png') })

    // A destination this panel has never seen, added to the server's answer, renders from the answer alone.
    await dialog.getByRole('button', { name: 'Cancel' }).click()
    await page.route(`**/api/shots/${hall.shot.id}/video-plans*`, async route => {
      const response = await route.fetch()
      const json = await response.json() as { plans: (PlanRow & Record<string, unknown>)[] }
      const stills = json.plans.find(item => item.profileId === STILLS)!
      json.plans.push({ ...stills, profileId: 'test-fictional-stills-video', name: 'Fictional stills video', shortName: 'Fictional stills', adapterId: 'test-fictional-stills-video' })
      await route.fulfill({ response, json })
    })
    await generate.click()
    await startOnDraft()
    await expect(destinations.getByRole('radio')).toHaveCount(4)
    await destinations.getByRole('radio', { name: /Fictional stills video/ }).click()
    await expect(plan).toHaveAttribute('data-profile', 'test-fictional-stills-video')
    await expect(plan).toContainText('cannot follow a performance')
    await expect(panel.getByRole('button', { name: 'Save choice' })).toHaveCount(0)
    await expect(review).toBeDisabled()
    // Explore from a still is the separate, ordinary path: following turns off and the end frame and engines return.
    await plan.getByRole('button', { name: 'Explore from a still' }).click()
    await expect(followBox).not.toBeChecked()
    await expect(dialog.getByRole('combobox', { name: 'End frame' })).toBeVisible()
    await expect(dialog.getByRole('radiogroup', { name: 'Video generation engine' })).toBeVisible()
    await dialog.getByRole('button', { name: 'Cancel' }).click()
    await page.unroute(`**/api/shots/${hall.shot.id}/video-plans*`)

    // What the server holds: the reviewed take and Muse, revision 1. The direct API refuses the image-only route.
    const choice = (await (await page.request.get(`/api/shots/${hall.shot.id}/video-choice`)).json()).choice
    expect(choice).toMatchObject({ revision: 1, mode: 'FollowPerformance', renderJobId: reviewed!.jobId, contentHash: reviewedHash, fromFrame: 0, toFrame: 120, destinationId: MUSE })
    const refused = await page.request.put(`/api/shots/${hall.shot.id}/video-choice`, { data: {
      expectedRevision: 1, renderJobId: reviewed!.jobId, contentHash: reviewedHash, fromFrame: 0, toFrame: 120, destinationId: STILLS, mode: 'FollowPerformance',
    } })
    expect(refused.status()).toBe(400)
    expect(await refused.text()).toContain('cannot follow a performance')
    // Nothing was prepared, queued or sent anywhere.
    const after = await (await page.request.get('/api/studio')).json() as { jobs: { shotId: string }[] }
    expect(after.jobs.filter(job => job.shotId === hall.shot.id).length).toBe(jobsBefore)
    expect((await (await page.request.get(`/api/shots/${hall.shot.id}/manifests`)).json() as unknown[]).length).toBe(manifestsBefore)
    expect(writes).toEqual([`PUT /api/shots/${hall.shot.id}/video-choice`])
    expect(foreign, 'The page asked another host').toEqual([])
    testInfo.annotations.push({ type: 'v01', description: JSON.stringify({ reviewed: reviewed!.jobId, decoy: decoy.jobId, reviewedHash, decoyHash, plansRead: plansSeen.length, writes }) })
    verifyConsole()
  }
})
