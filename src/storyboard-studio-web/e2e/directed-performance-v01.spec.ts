import { expect, test } from '@playwright/test'
import { createHall, failOnConsoleErrors, renderTake } from './directedPerformanceHall'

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
    // A body is read after its response has arrived, and a reload throws away
    // the page's responses with any body still being read. Every read is kept,
    // so the journey can let them finish before the page goes.
    const reads: Promise<unknown>[] = []
    page.on('response', response => {
      if (response.url().includes(`/api/shots/${hall.shot.id}/video-plans`) && response.ok())
        reads.push(response.json().then(json => plansSeen.push(json as PlansRow)))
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
    await Promise.all(reads)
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
    // Removed once any answer it is still rewriting is delivered, so none is
    // cut off when the page closes.
    await page.unrouteAll({ behavior: 'wait' })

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
    await Promise.all(reads)
    testInfo.annotations.push({ type: 'v01', description: JSON.stringify({ reviewed: reviewed!.jobId, decoy: decoy.jobId, reviewedHash, decoyHash, plansRead: plansSeen.length, writes }) })
    verifyConsole()
  }
})
