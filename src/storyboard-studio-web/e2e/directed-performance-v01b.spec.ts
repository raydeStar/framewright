import { expect, test, type APIResponse } from '@playwright/test'
import { spawnSync } from 'node:child_process'
import { randomBytes } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { createServer, type Server } from 'node:http'
import { createHall, failOnConsoleErrors, renderTake } from './directedPerformanceHall'

/**
 * V01b · Meta Muse Video 2, in the real application, against a stand-in Meta
 * this test starts on 127.0.0.1:5185. The e2e server is pointed there by its
 * launcher and can reach nothing else. The artist switches the route on and
 * saves a generated test key in Production setup, prepares a Muse packet from
 * the reviewed blockout take, reads the consent, and approves it. The server
 * uploads, creates and polls the stand-in, downloads a real H.264 take,
 * archives the original and imports a muted copy that is not current and not
 * approved. Status and the take reopen exactly after reloads. Nothing reaches
 * Meta: the real protocol is a planning assumption dated 2026-12-17.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type ShotRow = { id: string; version: number; currentAssetId?: string | null; approval: string; stage: string }
type JobRow = { id: string; shotId: string; adapterId?: string | null; state: string }
type TakeRow = { jobId: string; state: string; remoteVideoId?: string | null; remoteStatus?: string | null; editingAssetId?: string | null; editingUrl?: string | null; originalAssetId?: string | null; stale: boolean }
type MetaCall = { method: string; path: string; authorization?: string; body: Buffer }
const MUSE = 'meta-muse-video-2'
const H3 = 'comfyui-h3-blockout-motion'
const local = { 'X-Storyboard-Studio': '1' }

/** A Meta that answers only the four calls of the planned protocol, and counts every one. */
function standInMeta(take: Buffer) {
  const calls: MetaCall[] = []
  const polls = new Map<string, number>()
  let hold = true
  let files = 0
  let videos = 0
  const server: Server = createServer(async (request, response) => {
    const chunks: Buffer[] = []
    for await (const chunk of request) chunks.push(chunk as Buffer)
    const path = new URL(request.url ?? '/', 'http://127.0.0.1').pathname
    calls.push({ method: request.method ?? '', path, authorization: request.headers.authorization, body: Buffer.concat(chunks) })
    const json = (status: number, value: unknown) => { response.writeHead(status, { 'content-type': 'application/json' }); response.end(JSON.stringify(value)) }
    if (request.method === 'POST' && path === '/v1/files') return json(200, { id: `file-e2e-${++files}`, object: 'file' })
    if (request.method === 'POST' && path === '/v1/videos') return json(200, { id: `video-e2e-${++videos}`, status: 'queued' })
    const content = /^\/v1\/videos\/([^/]+)\/content$/.exec(path)
    if (request.method === 'GET' && content) { response.writeHead(200, { 'content-type': 'video/mp4', 'content-length': String(take.length) }); return response.end(take) }
    const status = /^\/v1\/videos\/([^/]+)$/.exec(path)
    if (request.method === 'GET' && status) {
      const id = status[1]
      const count = (polls.get(id) ?? 0) + 1
      polls.set(id, count)
      if (count === 1) return json(200, { id, status: 'queued' })
      if (hold || count < 3) return json(200, { id, status: 'in_progress', progress: 50 })
      return json(200, { id, status: 'completed', progress: 100, usage: { video_seconds: 5 } })
    }
    return json(404, { error: { message: 'Not part of the stand-in.' } })
  })
  return {
    calls,
    release: () => { hold = false },
    listen: () => new Promise<void>((resolve, reject) => { server.once('error', reject); server.listen(5185, '127.0.0.1', () => resolve()) }),
    close: () => new Promise<void>(resolve => { server.closeAllConnections(); server.close(() => resolve()) }),
  }
}

/** A real 5 s, 1280 × 720, 24 fps H.264 take with sound, as Meta is planned to return one. Null without FFmpeg. */
function makeTake(path: string) {
  const made = spawnSync('ffmpeg', ['-hide_banner', '-loglevel', 'error', '-y',
    '-f', 'lavfi', '-i', 'testsrc2=size=1280x720:rate=24', '-f', 'lavfi', '-i', 'sine=frequency=440:sample_rate=48000',
    '-frames:v', '120', '-t', '5', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-shortest', '-movflags', '+faststart', path], { encoding: 'utf8' })
  return made.status === 0 ? readFileSync(path) : null
}

let restore: (() => Promise<void>) | undefined
test.afterEach(async () => {
  const pending = restore
  restore = undefined
  await pending?.()
})

test('Muse Video 2 uploads only what the artist approved, polls the stand-in to a muted take that is not current, and reopens after reload', async ({ page }, testInfo) => {
  test.setTimeout(300_000)
  const verifyConsole = failOnConsoleErrors(page)
  const key = `fw-e2e-meta-${randomBytes(16).toString('hex')}`
  const before = await (await page.request.get('/api/projects')).json() as ProjectRow[]
  const original = before.find(project => project.isActive)!
  const setupBefore = await (await page.request.get('/api/setup/generation')).json()
  expect(setupBefore.meta).toMatchObject({ museVideoEnabled: false })
  expect((await (await page.request.get('/api/integrations/meta/credential')).json()).isConfigured).toBe(false)
  const take = makeTake(testInfo.outputPath('stand-in-take.mp4'))
  test.skip(take === null, 'No FFmpeg on this machine to make the stand-in take. Recorded as not run.')
  const meta = standInMeta(take!)
  await meta.listen()
  const name = `V01b ${testInfo.project.name} ${Date.now()}`
  let shotId: string | undefined
  restore = async () => {
    // Let an attempt still being followed finish against the stand-in before it goes away.
    meta.release()
    for (let wait = 0; shotId && wait < 60; wait++) {
      const jobs = (await (await page.request.get('/api/studio')).json() as { jobs: JobRow[] }).jobs
      if (!jobs.some(job => job.shotId === shotId && job.adapterId === MUSE && (job.state === 'Queued' || job.state === 'Running'))) break
      await new Promise(resolve => setTimeout(resolve, 250))
    }
    await page.request.put('/api/setup/generation', { headers: local, data: {
      comfyUiEndpoint: setupBefore.comfyUi.endpoint, comfyUiImagesEnabled: setupBefore.comfyUi.imagesEnabled,
      comfyUiVideoEnabled: setupBefore.comfyUi.videoEnabled, codexOneClickImages: setupBefore.codex.oneClickImages,
      comfyUiBlockoutMotionEnabled: setupBefore.comfyUi.blockoutMotionEnabled, metaMuseVideoEnabled: false,
    } })
    await page.request.delete('/api/integrations/meta/credential', { headers: local })
    await page.request.post(`/api/projects/${original.id}/activate`)
    const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
    const created = projects.find(project => project.name === name)
    if (created) await page.request.delete(`/api/projects/${created.id}?acceptRatifiedLoss=true`)
    await meta.close()
  }

  // Every answer the page or this test reads is searched for the key at the end. The asset event
  // stream never ends, so it cannot be read whole; it carries asset events only.
  const bodies: Promise<string>[] = []
  page.on('response', response => {
    const type = response.headers()['content-type'] ?? ''
    if (/json|text|javascript|html/.test(type) && !type.includes('event-stream')) bodies.push(response.text().catch(() => ''))
  })
  const read = (response: APIResponse) => { bodies.push(response.text().catch(() => '')); return response }

  const hall = await createHall(page, name)
  shotId = hall.shot.id
  const reviewed = await renderTake(page, hall.sceneId, hall.shot.id, 0)
  test.skip(reviewed === null, 'The test server has no FFmpeg, so it cannot encode a real blockout take. Recorded as not run.')
  const origin = new URL(page.url()).origin
  const foreign: string[] = []
  page.on('request', request => { const url = new URL(request.url()); if (url.protocol.startsWith('http') && url.origin !== origin) foreign.push(request.url()) })

  // Production setup: the switch, saved with the generation settings, and the key in its own slot.
  await page.reload()
  await page.getByRole('button', { name: 'Settings', exact: true }).click()
  const drawer = page.getByTestId('setup-drawer')
  const card = drawer.getByTestId('meta-muse-setup')
  await expect(card).toContainText('Off · planning only')
  const museSwitch = card.getByRole('switch', { name: /Edit blockout takes with Meta Muse Video 2/ })
  await expect(museSwitch).not.toBeChecked()
  await museSwitch.check()
  await drawer.getByRole('button', { name: 'Save generation settings' }).click()
  await expect(drawer.getByText('Generation settings saved')).toBeVisible()
  await expect(card).toContainText('Switched on · needs a key')
  const keyField = card.getByLabel('Meta key')
  await expect(keyField).toHaveAttribute('type', 'password')
  await keyField.fill(key)
  await card.getByRole('button', { name: 'Encrypt and store Meta key' }).click()
  await expect(card.getByTestId('meta-credential')).toContainText('A Meta API key is saved for this Windows user')
  await expect(keyField).toHaveValue('')
  await expect(card).toContainText('Ready · nothing is uploaded without your approval')
  await card.scrollIntoViewIfNeeded()
  await page.screenshot({ path: testInfo.outputPath('v01b-setup.png') })
  await drawer.getByRole('button', { name: 'Done' }).click()
  expect(meta.calls, 'Saving the key contacted Meta').toEqual([])

  const studioBefore = await (await page.request.get('/api/studio')).json() as { shots: ShotRow[] }
  const shotBefore = studioBefore.shots.find(item => item.id === hall.shot.id)!

  // The video panel: following the reviewed take, on Muse, now preparable.
  await page.getByRole('button', { name: /Open HALL-010,/ }).click()
  const generate = page.getByRole('button', { name: 'Generate another pass' })
  await expect(generate).toBeVisible({ timeout: 15_000 })
  await generate.click()
  const dialog = page.getByRole('dialog', { name: 'Generate HALL-010 video' })
  const start = dialog.getByRole('combobox', { name: 'Start frame' })
  await expect(start.locator(`option[value="${hall.startCandidateId}"]`)).toHaveCount(1)
  await start.selectOption(hall.startCandidateId)
  const followBox = dialog.getByTestId('video-follow-motion').getByRole('checkbox', { name: /Follow the animated blockout take/ })
  await followBox.check()
  const panel = dialog.getByTestId('video-follow-plan')
  await expect(panel.getByRole('combobox', { name: 'Performance guide' })).toHaveValue(reviewed!.jobId)
  const museRadio = panel.getByRole('radiogroup', { name: 'Video destination' }).getByRole('radio', { name: /Muse Video 2/ })
  await museRadio.click()
  await expect(museRadio).toHaveAttribute('aria-checked', 'true')
  await expect(museRadio).not.toContainText('planning only')
  await expect(panel.getByTestId('video-plan')).toContainText('Scaled from 1920 × 1080 to 1280 × 720')
  const review = dialog.getByRole('button', { name: 'Review what is uploaded' })
  await expect(review).toBeEnabled()
  const preparedResponse = page.waitForResponse(response => response.url().endsWith(`/api/shots/${hall.shot.id}/hosted-video/${MUSE}`) && response.request().method() === 'POST')
  await review.click()
  const prepared = await (await preparedResponse).json() as { id: string; manifestHash: string; videoSeed?: number | null }
  expect(prepared.videoSeed ?? null).toBeNull()

  // The consent: every file by tag, role, sent name, size and hash; the estimate; what Meta keeps.
  const consent = dialog.getByTestId('hosted-consent')
  await expect(consent).toHaveAttribute('data-manifest-hash', prepared.manifestHash)
  await expect(consent).toContainText('Approve this upload to Meta')
  await expect(consent).toContainText('nothing has been uploaded yet')
  await expect(consent).toContainText('about $0.80 an attempt (planning assumption, 2026-12-17)')
  const files = consent.getByRole('list', { name: 'Files that would be uploaded' }).getByRole('listitem')
  await expect(files).toHaveCount(3)
  await expect(files.nth(0)).toContainText(/@Video1 · guidesent as guide\.mp4 · from hall-010-[^·]+ · [\d.]+ (KB|MB) · sha256 [0-9a-f]{8}/)
  await expect(files.nth(1)).toContainText(/@Image1 · looksent as look\.png · from hall-010-start-draft · [\d.]+ KB · sha256 [0-9a-f]{8}/)
  await expect(files.nth(2)).toContainText(/@Image2 · castsent as cast\.png · from actor · [\d.]+ KB · sha256 [0-9a-f]{8}/)
  const notices = consent.getByRole('list', { name: 'What happens to them' })
  await expect(notices).toContainText('outside zero data retention')
  await expect(notices).toContainText('expire after 30 days')
  await expect(notices).toContainText('Meta keeps the uploaded files')
  await expect(notices).toContainText('planning assumptions dated 2026-12-17')
  const upload = dialog.getByRole('button', { name: 'Upload and generate' })
  await expect(upload).toBeEnabled()
  await consent.scrollIntoViewIfNeeded()
  await page.screenshot({ path: testInfo.outputPath('v01b-consent.png') })

  // Nothing is sent without that approval: not through the ordinary dispatch, not with a changed list, not without the local header.
  const consentRead = await read(await page.request.get(`/api/manifests/${prepared.id}/hosted-consent`)).json() as { consentDigest: string; manifestHash: string; files: { sha256: string }[] }
  const viaDispatch = read(await page.request.post(`/api/manifests/${prepared.id}/dispatch`, { data: { expectedManifestHash: prepared.manifestHash, adapterId: MUSE } }))
  expect(viaDispatch.status()).toBe(409)
  expect(await viaDispatch.text()).toContain('Nothing was uploaded')
  const viaH3 = read(await page.request.post(`/api/manifests/${prepared.id}/dispatch`, { data: { expectedManifestHash: prepared.manifestHash, adapterId: H3 } }))
  expect(viaH3.status()).toBe(400)
  const staleList = read(await page.request.post(`/api/manifests/${prepared.id}/hosted-generate`, { headers: local, data: { expectedManifestHash: prepared.manifestHash, consentDigest: '0'.repeat(64) } }))
  expect(staleList.status()).toBe(409)
  const noHeader = read(await page.request.post(`/api/manifests/${prepared.id}/hosted-generate`, { data: { expectedManifestHash: consentRead.manifestHash, consentDigest: consentRead.consentDigest } }))
  expect(noHeader.status()).toBe(403)
  expect(meta.calls, 'Something reached Meta before approval').toEqual([])
  expect((await (await page.request.get('/api/studio')).json() as { jobs: JobRow[] }).jobs.filter(job => job.adapterId === MUSE)).toEqual([])

  // Approve: uploading and creating happen together, and the attempt is followed on the shot.
  await upload.click()
  await expect(dialog).toHaveCount(0)
  const takes = page.getByTestId('hosted-takes')
  const row = takes.getByTestId('hosted-take').first()
  await expect(row).toContainText('Meta: in_progress (video-e2e-1)', { timeout: 30_000 })
  await expect(row).toHaveAttribute('data-profile-id', MUSE)
  await expect(row).toContainText('Meta Muse Video 2 · ')
  await expect(row).toHaveAttribute('data-state', 'Running')
  const jobId = await row.getAttribute('data-job-id')
  expect(meta.calls.filter(call => call.method === 'POST' && call.path === '/v1/videos')).toHaveLength(1)
  await takes.scrollIntoViewIfNeeded()
  await page.screenshot({ path: testInfo.outputPath('v01b-polling.png') })

  // Reload while Meta is still working: the same attempt, the same status, nothing sent again.
  const opener = page.getByRole('button', { name: /Open HALL-010,/ })
  const reopenShot = async () => {
    await page.reload()
    await expect(takes.or(opener).first()).toBeVisible({ timeout: 15_000 })
    if (!await takes.isVisible()) await opener.click()
    await expect(takes).toBeVisible({ timeout: 15_000 })
  }
  await reopenShot()
  await expect(row).toHaveAttribute('data-job-id', jobId!)
  await expect(row).toContainText('Meta: in_progress (video-e2e-1)')
  expect(meta.calls.filter(call => call.method === 'POST')).toHaveLength(4)

  // Meta finishes: the take comes back muted, beside the shot, not current and not approved.
  meta.release()
  await expect(row).toHaveAttribute('data-state', 'Completed', { timeout: 60_000 })
  await expect(row).toContainText('Ready to review · not current · not approved · Meta: completed (video-e2e-1)')
  await expect(row).toContainText('Meta reported {"video_seconds":5}')
  const video = row.getByTestId('hosted-take-video')
  await expect(video).toHaveJSProperty('muted', true)
  const editingSrc = await video.getAttribute('src')
  await expect(row.getByRole('link', { name: /original with Meta/ })).toBeVisible()
  await takes.scrollIntoViewIfNeeded()
  await page.screenshot({ path: testInfo.outputPath('v01b-take.png') })

  // What the stand-in received: three uploads by role, one create, a poll sequence, one download; the bearer from the slot.
  const uploads = meta.calls.filter(call => call.path === '/v1/files')
  expect(uploads.map(call => /filename="?([^";\r\n]+)"?/.exec(call.body.toString('latin1'))?.[1])).toEqual(['guide.mp4', 'look.png', 'cast.png'])
  expect(uploads.map(call => /name="?purpose"?[^\r\n]*\r\n(?:[^\r\n]+\r\n)*\r\n([^\r\n]+)/.exec(call.body.toString('latin1'))?.[1])).toEqual(['video_reference', 'image_reference', 'image_reference'])
  const creates = meta.calls.filter(call => call.path === '/v1/videos')
  expect(creates).toHaveLength(1)
  const body = JSON.parse(creates[0].body.toString('utf8')) as Record<string, unknown>
  expect(Object.keys(body)).toEqual(['model', 'duration', 'ratio', 'resolution', 'reference_videos', 'reference_images', 'prompt', 'user'])
  expect(body).toMatchObject({ model: 'muse-video-2.0', duration: 5, ratio: '16:9', resolution: '720p', reference_videos: [{ file_id: 'file-e2e-1' }], reference_images: [{ file_id: 'file-e2e-2' }, { file_id: 'file-e2e-3' }] })
  expect(String(body.prompt)).toMatch(/@Video1[\s\S]*@Image1[\s\S]*@Image2/)
  expect(String(body.user)).toMatch(/^fw-[0-9a-f]{32}$/)
  expect(JSON.stringify(body)).not.toMatch(/seed|[A-Za-z]:\\\\|\/Users\/|\/home\/|<Picture|<Video/)
  expect(meta.calls.every(call => call.authorization === `Bearer ${key}`)).toBe(true)
  expect(meta.calls.filter(call => call.path === '/v1/videos/video-e2e-1').length).toBeGreaterThanOrEqual(3)
  expect(meta.calls.filter(call => call.path === '/v1/videos/video-e2e-1/content')).toHaveLength(1)
  expect(meta.calls).toHaveLength(uploads.length + 1 + meta.calls.filter(call => call.path === '/v1/videos/video-e2e-1').length + 1)

  // The shot itself is untouched: same current image, same approval; the take is a Muse take, not the shot's video.
  const studioAfter = await (await page.request.get('/api/studio')).json() as { shots: ShotRow[]; jobs: JobRow[] }
  const shotAfter = studioAfter.shots.find(item => item.id === hall.shot.id)!
  expect({ current: shotAfter.currentAssetId, approval: shotAfter.approval, version: shotAfter.version, stage: shotAfter.stage })
    .toEqual({ current: shotBefore.currentAssetId, approval: shotBefore.approval, version: shotBefore.version, stage: shotBefore.stage })
  expect(studioAfter.jobs.filter(job => job.adapterId === MUSE).map(job => [job.id, job.state])).toEqual([[jobId, 'Completed']])
  const saved = await read(await page.request.get(`/api/shots/${hall.shot.id}/hosted-takes`)).json() as { takes: TakeRow[] }
  // V01b's own route still answers, as an alias for Meta's takes.
  expect(await read(await page.request.get(`/api/shots/${hall.shot.id}/muse-takes`)).json()).toEqual(saved)
  expect(saved.takes).toHaveLength(1)
  expect(saved.takes[0]).toMatchObject({ jobId, state: 'Completed', remoteVideoId: 'video-e2e-1', remoteStatus: 'completed', stale: false, editingUrl: editingSrc })
  expect(saved.takes[0].originalAssetId).toBeTruthy()
  expect(saved.takes[0].originalAssetId).not.toBe(saved.takes[0].editingAssetId)
  expect(shotAfter.currentAssetId).not.toBe(saved.takes[0].editingAssetId)

  // Reload once more: the take reopens exactly as it was left.
  await reopenShot()
  await expect(row).toHaveAttribute('data-job-id', jobId!)
  await expect(row).toHaveAttribute('data-state', 'Completed')
  await expect(row.getByTestId('hosted-take-video')).toHaveAttribute('src', editingSrc!)
  expect(meta.calls.filter(call => call.path === '/v1/videos' || call.path === '/v1/files')).toHaveLength(4)

  // The key is in no answer the page or this test read.
  for (const path of ['/api/studio', '/api/setup/generation', '/api/integrations', '/api/integrations/meta/credential', `/api/shots/${hall.shot.id}/manifests`, `/api/manifests/${prepared.id}/hosted-consent`, '/api/generation/adapters'])
    read(await page.request.get(path))
  const texts = await Promise.all(bodies)
  expect(texts.length).toBeGreaterThan(10)
  expect(texts.filter(text => text.includes(key)), 'The Meta key appeared in a response').toEqual([])
  expect(foreign, 'The page asked another host').toEqual([])
  testInfo.annotations.push({ type: 'v01b', description: JSON.stringify({ jobId, calls: meta.calls.map(call => `${call.method} ${call.path}`), responsesScanned: texts.length }) })
  verifyConsole()
})
