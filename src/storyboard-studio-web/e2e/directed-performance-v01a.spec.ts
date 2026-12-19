import { readFileSync } from 'node:fs'
import { expect, test } from '@playwright/test'
import { createHall, failOnConsoleErrors, renderTake } from './directedPerformanceHall'

/**
 * V01a · the manual route in the real application. The artist exports
 * HALL-010's pinned guide as a folder for a tool Framewright has no connection
 * to, downloads it, imports the take that tool returned against the folder's
 * return ID, imports the same file again without a second attempt, and sees
 * the export refuse returns once the shot follows another take. The returned
 * take is never the shot's video. Nothing is uploaded, prepared or queued.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type StudioRow = { shots: { id: string; version: number; currentAssetId?: string | null }[]; jobs: { shotId: string }[] }
type ExportsRow = { exports: { returnId: string; stale?: string | null; files: { path: string; sha256: string }[]; takes: { attempt: number; contentHash: string }[] }[] }
const local = { 'X-Storyboard-Studio': '1' }

let restore: (() => Promise<void>) | undefined
test.afterEach(async () => {
  const pending = restore
  restore = undefined
  await pending?.()
})

test('a guide exports as a folder, a returned take comes back against it once, and a re-pinned shot refuses it', async ({ page }, testInfo) => {
  test.setTimeout(300_000)
  const verifyConsole = failOnConsoleErrors(page)
  const before = await (await page.request.get('/api/projects')).json() as ProjectRow[]
  const original = before.find(project => project.isActive)!
  const setupBefore = await (await page.request.get('/api/setup/generation')).json()
  const setup = (followMotion: boolean) => page.request.put('/api/setup/generation', { headers: local, data: {
    comfyUiEndpoint: setupBefore.comfyUi.endpoint, comfyUiImagesEnabled: setupBefore.comfyUi.imagesEnabled,
    comfyUiVideoEnabled: setupBefore.comfyUi.videoEnabled, codexOneClickImages: setupBefore.codex.oneClickImages,
    comfyUiBlockoutMotionEnabled: followMotion,
  } })
  const name = `V01a ${testInfo.project.name} ${Date.now()}`
  restore = async () => {
    await setup(Boolean(setupBefore.comfyUi.blockoutMotionEnabled))
    await page.request.post(`/api/projects/${original.id}/activate`)
    const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
    const created = projects.find(project => project.name === name)
    if (created) await page.request.delete(`/api/projects/${created.id}?acceptRatifiedLoss=true`)
  }

  const hall = await createHall(page, name)
  expect((await setup(true)).ok()).toBe(true)
  const reviewed = await renderTake(page, hall.sceneId, hall.shot.id, 0)
  test.skip(reviewed === null, 'The test server has no FFmpeg, so it cannot encode a real blockout take. Recorded as not run.')
  const decoy = (await renderTake(page, hall.sceneId, hall.shot.id, 1))!
  const studioBefore = await (await page.request.get('/api/studio')).json() as StudioRow
  const shotBefore = studioBefore.shots.find(item => item.id === hall.shot.id)!
  const jobsBefore = studioBefore.jobs.filter(job => job.shotId === hall.shot.id).length
  // What the outside tool "returns" is a real encoded video: the decoy take's bytes, under another name.
  const plans = await (await page.request.get(`/api/shots/${hall.shot.id}/video-plans?expectedShotVersion=${shotBefore.version}&renderJobId=${decoy.jobId}`)).json() as { guide: { assetId: string } }
  const returned = Buffer.from(await (await page.request.get(`/api/assets/${plans.guide.assetId}/content`)).body())
  expect(returned.subarray(4, 8).toString('latin1')).toBe('ftyp')

  await page.reload()
  const origin = new URL(page.url()).origin
  const foreign: string[] = []
  const writes: string[] = []
  page.on('request', request => {
    const url = new URL(request.url())
    if (url.protocol.startsWith('http') && url.origin !== origin) foreign.push(request.url())
    if (request.method() !== 'GET') writes.push(`${request.method()} ${url.pathname}`)
  })

  await page.getByRole('button', { name: /Open HALL-010,/ }).click()
  const generate = page.getByRole('button', { name: 'Generate another pass' })
  await expect(generate).toBeVisible({ timeout: 15_000 })
  await generate.click()
  const dialog = page.getByRole('dialog', { name: 'Generate HALL-010 video' })
  const start = dialog.getByRole('combobox', { name: 'Start frame' })
  await start.selectOption(hall.startCandidateId)
  const follow = dialog.getByTestId('video-follow-motion')
  await follow.getByRole('checkbox', { name: /Follow the animated blockout take/ }).check()
  const panel = follow.getByTestId('video-follow-plan')
  const guidePicker = panel.getByRole('combobox', { name: 'Performance guide' })
  await guidePicker.selectOption(reviewed!.jobId)
  await panel.getByRole('button', { name: 'Save choice' }).click()
  await expect(panel.getByRole('button', { name: 'Choice saved' })).toBeVisible()

  // Export: a folder for the named tool, its return ID shown, nothing uploaded.
  const exchange = dialog.getByTestId('guide-exchange')
  await expect(exchange.getByRole('button', { name: 'Export guide' })).toBeEnabled()
  await exchange.getByRole('textbox', { name: 'Outside tool' }).fill('Studio X')
  await exchange.getByRole('button', { name: 'Export guide' }).click()
  await expect(exchange.getByRole('status').filter({ hasText: 'Guide exported' })).toBeVisible()
  const row = exchange.getByTestId('guide-export')
  await expect(row).toHaveCount(1)
  await expect(row).toHaveAttribute('data-stale', 'false')
  await expect(row).toContainText('Studio X')
  // The guide, the start draft, the actor's picture, the direction, the timing sheet, the instructions and the manifest.
  await expect(row).toContainText('7 files · 120 frames (5 s)')
  const returnId = (await row.getAttribute('data-return-id'))!
  const short = returnId.replace(/-/g, '').slice(0, 8)
  await expect(row).toContainText(`return ID ${short}`)

  // The download is the folder: a zip whose entries carry the files the export lists.
  const [download] = await Promise.all([page.waitForEvent('download'), row.getByRole('link', { name: 'Download folder' }).click()])
  expect(download.suggestedFilename()).toBe(`hall-010-guide-${short}.zip`)
  const zip = readFileSync(await download.path())
  expect(zip.subarray(0, 2).toString('latin1')).toBe('PK')
  const listed = await (await page.request.get(`/api/shots/${hall.shot.id}/video-guide-exports`)).json() as ExportsRow
  expect(listed.exports[0].files.map(file => file.path)).toEqual(['guide/hall-010-guide.mp4', 'stills/01-start-frame.png', 'stills/02-actor.png', 'direction.txt', 'timing.csv', 'README.txt', 'manifest.json'])
  for (const file of listed.exports[0].files) expect(zip.includes(Buffer.from(file.path, 'utf8')), file.path).toBe(true)

  // Import: the returned take comes back against the folder's return ID as attempt 1, not as the shot's video.
  await row.getByLabel(`Returned take for ${short}`).setInputFiles({ name: 'studio-x-take.mp4', mimeType: 'video/mp4', buffer: returned })
  await row.getByRole('textbox', { name: `Settings for ${short}` }).fill('seed 7, motion strength 0.6')
  await row.getByRole('button', { name: 'Import take' }).click()
  await expect(exchange.getByRole('status').filter({ hasText: 'Imported as attempt 1. It is not current and not approved.' })).toBeVisible()
  const take = row.getByTestId('returned-take')
  await expect(take).toHaveCount(1)
  await expect(take).toContainText(/Attempt 1 · Studio X · \d+ × \d+ · 120 frames at 24 fps/)
  await expect(take).toContainText('Its tool and settings are as typed, not verified.')
  await expect(take).toContainText('Not current and not approved')
  await expect(take.locator('video')).toHaveAttribute('src', /\/api\/assets\/.+\/content/)
  await exchange.scrollIntoViewIfNeeded()
  await page.screenshot({ path: testInfo.outputPath('v01a-exported-and-returned.png') })

  // The same file again is the same attempt, not a second one.
  await row.getByLabel(`Returned take for ${short}`).setInputFiles({ name: 'studio-x-take-again.mp4', mimeType: 'video/mp4', buffer: returned })
  await row.getByRole('button', { name: 'Import take' }).click()
  await expect(exchange.getByRole('status').filter({ hasText: 'That file is already attempt 1; nothing new was added.' })).toBeVisible()
  await expect(row.getByTestId('returned-take')).toHaveCount(1)

  // Re-pinning the shot to the other take makes the export refuse returns, and say why.
  await guidePicker.selectOption(decoy.jobId)
  await panel.getByRole('button', { name: 'Save choice' }).click()
  await expect(panel.getByRole('button', { name: 'Choice saved' })).toBeVisible()
  await expect(row).toHaveAttribute('data-stale', 'true')
  await expect(row).toContainText('now follows a different take')
  await expect(row.getByRole('button', { name: 'Import take' })).toHaveCount(0)
  await page.screenshot({ path: testInfo.outputPath('v01a-stale-after-repin.png') })
  const refused = await page.request.post(`/api/shots/${hall.shot.id}/video-guide-exports/${returnId}/takes`, { headers: local, multipart: {
    file: { name: 'late.mp4', mimeType: 'video/mp4', buffer: Buffer.concat([returned, Buffer.from('late')]) }, tool: 'Studio X', settings: '',
  } })
  expect(refused.status()).toBe(409)

  // Reopening the shot shows the export, its one take, and its stale reason as they were saved.
  await dialog.getByRole('button', { name: 'Close video generator' }).click()
  await page.reload()
  // The studio reopens on the shot it was showing.
  await expect(page.getByRole('button', { name: 'Generate another pass' })).toBeVisible({ timeout: 15_000 })
  await page.getByRole('button', { name: 'Generate another pass' }).click()
  const reopened = page.getByRole('dialog', { name: 'Generate HALL-010 video' }).getByTestId('guide-export')
  await expect(reopened).toHaveAttribute('data-stale', 'true')
  await expect(reopened.getByTestId('returned-take')).toHaveCount(1)

  // The shot's own video and its jobs did not change, and nothing left this computer.
  const studioAfter = await (await page.request.get('/api/studio')).json() as StudioRow
  const shotAfter = studioAfter.shots.find(item => item.id === hall.shot.id)!
  expect(shotAfter.currentAssetId).toBe(shotBefore.currentAssetId)
  expect(studioAfter.jobs.filter(job => job.shotId === hall.shot.id).length).toBe(jobsBefore)
  expect(foreign).toEqual([])
  expect(writes.filter(write => /generation|dispatch|manifests|blockout-motion/.test(write))).toEqual([])
  verifyConsole()
})
