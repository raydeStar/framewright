import { expect, test, type Locator, type Page } from '@playwright/test'
import { createHash } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

/**
 * G02 · an approved motion candidate exported as a game-engine motion package,
 * by hand, in the real application (docs/goals/directed-performance.md, G02).
 *
 * HALL-010 as P04 leaves it: the actor's left hand holds the door from frame 42
 * to 60 and a candidate has been made. Before it is approved the package panel
 * offers nothing. Once approved, the artist names the clip, says the knock is a
 * sound, and exports; the stand-in compiler builds the folder and Framewright
 * verifies it before offering the zip. The same choices give the same package;
 * a changed kind makes revision 2 beside revision 1. The download is the same
 * bytes every time, and nothing the browser is told names a folder on the
 * server. After a reload both revisions are as they were. On the tablet every
 * control is tapped; on the desktop the download is opened from the keyboard.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type Performance = { revision: number; payload: Record<string, unknown> & { spans: Record<string, unknown>[] } }
type Attempt = { id: string; number: number; state: string; decision: string; clipContentHash: string | null; assembled?: boolean }
type MotionPackage = {
  id: string; revision: number; state: string; packageId: string; clipId: string; clipName: string; manifestSha256: string | null
  files: { path: string; sha256: string; bytes: number }[]; events: { name: string; kind: string; numerator: number; denominator: number }[]
}

const fixture = (name: string) => fileURLToPath(new URL(`../../../fixtures/glb/${name}`, import.meta.url))
const headers = { 'X-Storyboard-Studio': '1' }
const evidence = process.env.G02_EVIDENCE_DIR
const sha = (bytes: Buffer) => createHash('sha256').update(bytes).digest('hex')

function failOnConsoleErrors(page: Page) {
  const errors: string[] = []
  page.on('console', message => {
    if (message.type() === 'error' && !/status of (409|400)/.test(message.text())) errors.push(message.text())
  })
  page.on('pageerror', error => errors.push(error.message))
  return () => expect(errors, `Browser errors: ${errors.join('\n')}`).toEqual([])
}

/** A per-run copy of a fixture with its own scene name, so each browser project owns its own asset. */
function ownFixture(source: string, label: string) {
  const bytes = readFileSync(source)
  const jsonLength = bytes.readUInt32LE(12)
  const document = JSON.parse(bytes.subarray(20, 20 + jsonLength).toString('utf8'))
  document.scenes[0].name = `${document.scenes[0].name} ${label}`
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

async function importModel(page: Page, source: string, label: string) {
  const response = await page.request.post('/api/assets/models', {
    headers, multipart: { file: { name: `${label}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(source, label) } },
  })
  expect(response.ok(), await response.text()).toBe(true)
  return (await response.json()).id as string
}

/** The entry names of a zip, read from its central directory. */
function zipEntries(zip: Buffer) {
  const end = zip.lastIndexOf(Buffer.from([0x50, 0x4b, 0x05, 0x06]))
  expect(end).toBeGreaterThan(0)
  const count = zip.readUInt16LE(end + 10)
  let at = zip.readUInt32LE(end + 16)
  const names: string[] = []
  for (let i = 0; i < count; i++) {
    expect(zip.readUInt32LE(at)).toBe(0x02014b50)
    const nameLength = zip.readUInt16LE(at + 28)
    const extra = zip.readUInt16LE(at + 30)
    const comment = zip.readUInt16LE(at + 32)
    names.push(zip.subarray(at + 46, at + 46 + nameLength).toString('utf8'))
    at += 46 + nameLength + extra + comment
  }
  return names
}

let restore: (() => Promise<void>) | undefined
test.afterEach(async () => {
  const pending = restore
  restore = undefined
  await pending?.()
})

test('G02 · an approved motion candidate is exported as a versioned game-engine package, by hand', async ({ page }, testInfo) => {
  test.setTimeout(240_000)
  const verifyConsole = failOnConsoleErrors(page)
  const tablet = testInfo.project.name === 'tablet'
  const press = (target: Locator) => tablet ? target.tap() : target.click()
  const label = `g02-${testInfo.project.name}`
  const projectName = `G02 motion package ${testInfo.project.name}`
  const original = ((await (await page.request.get('/api/projects')).json()) as ProjectRow[]).find(project => project.isActive)!
  const created = await (await page.request.post('/api/projects', { headers, data: {
    name: projectName, production: projectName, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1280, deliveryHeight: 720,
  } })).json() as ProjectRow
  restore = async () => {
    await page.request.post(`/api/projects/${original.id}/activate`, { headers })
    const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
    for (const project of projects.filter(item => item.id === created.id || item.name === projectName))
      await page.request.delete(`/api/projects/${project.id}?acceptRatifiedLoss=true`, { headers })
  }
  await page.request.post(`/api/projects/${created.id}/activate`, { headers })

  // HALL-010 as P04 leaves it: the left hand holds the door from 42 to 60, and a candidate is made.
  const figure = await importModel(page, fixture('rigged-figure.glb'), `${label}-figure`)
  const clips = await importModel(page, fixture('clip-arm-raise.glb'), `${label}-clips`)
  const scene = await (await page.request.post('/api/scenes', { headers, data: { name: 'HALL-010' } })).json() as { id: string }
  const actorId = crypto.randomUUID()
  const doorId = crypto.randomUUID()
  const built = await page.request.put(`/api/scenes/${scene.id}`, { headers, data: {
    expectedVersion: 1, name: 'HALL-010',
    camera: { yaw: 0.6, pitch: 0.2, distance: 6, target: [0.2, 1, 0.2], fieldOfView: 40 },
    environment: { keyIntensity: 2.2, keyYaw: 0.8, keyPitch: 0.9, ambientIntensity: 1.4 },
    instances: [
      { id: actorId, assetId: figure, name: 'Hall actor', position: [0, 0, 0], rotation: [0, 0, 0], scale: [1, 1, 1],
        clip: { clipAssetId: clips, clipName: 'Arm raise', start: 0, end: 2, speed: 1, time: 0, loop: false, rootMotion: 'Hold', motionVersion: 2 } },
      { id: doorId, assetId: null, name: 'Door', position: [0.3, 0, 0.3], rotation: [0, 0, 0], scale: [1, 1, 1],
        placeholder: { shape: 'Box', size: [0.9, 2.0, 0.05] } },
    ],
  } })
  expect(built.ok(), await built.text()).toBe(true)
  const performanceUrl = `/api/scenes/${scene.id}/instances/${actorId}/performance`
  const projection = await (await page.request.get(performanceUrl)).json() as Performance
  const savedPerformance = await page.request.put(performanceUrl, { headers, data: {
    expectedSceneVersion: 2, expectedRevision: 0, idempotencyKey: crypto.randomUUID(),
    payload: {
      ...projection.payload, durationFrames: 120,
      spans: [{ ...projection.payload.spans[0], endFrame: 120 }],
      events: [{ id: 'grip', name: 'Grip', frame: 42 }, { id: 'knock', name: 'Knock', frame: 48 }, { id: 'release', name: 'Release', frame: 60 }, { id: 'plant', name: 'Rear foot plant', frame: 82 }],
      contacts: [{ id: 'handle', effector: 'LeftHand', propInstanceId: doorId, propAssetId: null, localTarget: [0, 1, 0], startFrame: 42, endFrame: 60, toleranceMm: 10 }],
      rationale: 'The knock stops the reach.',
    },
  } })
  expect(savedPerformance.ok(), await savedPerformance.text()).toBe(true)
  const made = await page.request.post(`/api/scenes/${scene.id}/instances/${actorId}/motion-candidates`, { headers, data: {
    expectedSceneVersion: 2, expectedPerformanceRevision: 1, contactId: 'handle', libraryId: 'fixture',
    spans: [{ actionId: 'idle', startFrame: 0, endFrame: 30 }, { actionId: 'reach', startFrame: 27, endFrame: 75 }],
    idempotencyKey: crypto.randomUUID(),
  } })
  expect(made.ok(), await made.text()).toBe(true)
  const attemptId = (await made.json() as Attempt).id
  await expect.poll(async () => (await (await page.request.get(`/api/motion-candidates/${attemptId}`)).json() as Attempt).state, { timeout: 60_000 }).toBe('Completed')
  // The stand-in offers animation-sequence unless FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE is set. Assembled, the clip is the
  // whole plan from frame 0, so the beats sit on the performance's own times (frames 42, 48 and 60 at 24 fps);
  // otherwise the clip is the reach span from frame 27 and they sit 27 frames earlier in it.
  const assembled = ((await (await page.request.get(`/api/motion-candidates/${attemptId}`)).json()) as Attempt).assembled === true
  expect(assembled).toBe(!process.env.FRAMEWRIGHT_E2E_RAC_NO_SEQUENCE)
  const at = assembled ? { grip: '7/4 s', knock: '2 s', release: '5/2 s' } : { grip: '5/8 s', knock: '7/8 s', release: '11/8 s' }
  const defaultClip = assembled ? 'Directed_performance_A1' : 'Arm_raise_A1'

  // Everything the browser is told about packages, kept to check it names no server folder.
  const told: string[] = []
  const foreign: string[] = []
  page.on('response', async response => {
    const url = new URL(response.url())
    if (/\/api\/motion-(candidates\/[^/]+\/motion-packages|packages\/[^/]+)$/.test(url.pathname)) told.push(await response.text())
  })
  page.on('request', request => {
    const url = new URL(request.url())
    if (url.protocol.startsWith('http') && !['127.0.0.1', 'localhost', '[::1]'].includes(url.hostname)) foreign.push(request.url())
  })

  const panel = page.getByTestId('motion-packages')
  const shoot = async (name: string, target: Locator = panel) => {
    await page.screenshot({ path: testInfo.outputPath(`${name}.png`) })
    if (evidence) {
      await target.scrollIntoViewIfNeeded()
      await page.screenshot({ path: `${evidence}/${name}-${testInfo.project.name}.png`, fullPage: false })
      await target.screenshot({ path: `${evidence}/${name}-${testInfo.project.name}-panel.png` })
    }
  }
  const openActor = async () => {
    await page.goto('/')
    await page.getByRole('button', { name: 'Scene', exact: true }).click()
    const picker = page.getByLabel('Open scene')
    if (await picker.isVisible()) await picker.selectOption(scene.id)
    await press(page.getByTestId('scene-objects').getByRole('button', { name: /^Hall actor/ }))
    await expect(panel).toBeVisible()
    await panel.scrollIntoViewIfNeeded()
    // The panel opens on demand: asking what can be packaged starts a compiler process.
    await expect(panel.getByTestId('motion-package-status')).toHaveCount(0)
    // Closed until the artist opens it, so nothing has been asked yet.
    expect(await panel.locator('details').first().evaluate(node => (node as HTMLDetailsElement).open)).toBe(false)
    await press(panel.getByTestId('motion-packages-summary'))
  }

  // Not approved yet: nothing to package.
  await openActor()
  await expect(panel.getByTestId('motion-packages-none')).toContainText('Approve a motion candidate first')
  await expect(panel.getByTestId('motion-package-export')).toHaveCount(0)
  await shoot('g02-01-nothing-approved')
  const approve = await page.request.post(`/api/motion-candidates/${attemptId}/decision`, { headers, data: { decision: 'Approved', note: 'The palm holds the handle.' } })
  expect(approve.ok(), await approve.text()).toBe(true)
  await press(panel.getByTestId('motion-packages-refresh'))

  // Approved: the panel says what will be built, with each event at its exact time in the clip.
  await expect(panel.getByTestId('motion-package-attempt')).toHaveValue(attemptId)
  await expect(panel.getByTestId('motion-package-status')).toHaveAttribute('data-exportable', 'true')
  await expect(panel.getByTestId('motion-package-status')).toContainText('framewright.motion-package/1')
  await expect(panel.getByTestId('motion-package-status')).toContainText('LeftHandIKAlpha')
  await expect(panel.getByTestId('motion-package-form')).toContainText('framewright-figure · MIT')
  await expect(panel.getByTestId('motion-package-clip-name')).toHaveValue(defaultClip)
  await expect(panel.getByTestId('motion-package-event-grip')).toContainText(at.grip)
  await expect(panel.getByTestId('motion-package-kind-grip')).toHaveAttribute('data-kind', 'contact_open')
  await expect(panel.getByTestId('motion-package-event-knock')).toContainText(at.knock)
  await expect(panel.getByTestId('motion-package-kind-knock')).toHaveValue('gameplay')
  await expect(panel.getByTestId('motion-package-event-release')).toContainText(at.release)
  await expect(panel.getByTestId('motion-package-kind-release')).toHaveAttribute('data-kind', 'contact_close')
  await expect(panel.getByTestId('motion-package-event-plant')).toHaveCount(0)
  await shoot('g02-02-ready')

  // A name an engine cannot hold is refused before anything starts.
  await panel.getByTestId('motion-package-clip-name').fill('Door knock')
  await expect(panel.getByTestId('motion-package-export')).toBeDisabled()
  await expect(panel).toContainText('Start with a letter; use letters, digits and underscores only.')

  // Name the clip, make the knock a sound, export.
  await panel.getByTestId('motion-package-clip-name').fill('Door_Knock')
  await panel.getByTestId('motion-package-kind-knock').selectOption('audio')
  await press(panel.getByTestId('motion-package-export'))
  await expect(page.getByText('Packaging Door_Knock revision 1 for a game engine.')).toBeVisible()
  const first = panel.getByTestId('motion-package-1')
  await expect(first).toHaveAttribute('data-state', 'Completed', { timeout: 60_000 })
  await expect(first.getByTestId('motion-package-state')).toHaveText('Packaged and verified')
  await expect(first).toContainText(`grip: Contact opens at ${at.grip} · knock: Audio at ${at.knock} · release: Contact closes at ${at.release}`)
  await expect(first.getByTestId('motion-package-manifest')).toContainText('10 files')
  const manifest1 = (await first.getAttribute('data-manifest'))!
  expect(manifest1).toMatch(/^[0-9a-f]{64}$/)
  await press(first.getByTestId('motion-package-files').locator('summary'))
  await expect(first.getByTestId('motion-package-files')).toContainText('clips/door-knock.fbx')
  await expect(first.getByTestId('motion-package-files')).toContainText('curves/door-knock-LeftHandIKAlpha.json')
  await expect(first.getByTestId('motion-package-files')).toContainText('license/LICENSE')
  await shoot('g02-03-revision-1', first)

  // The same choices again: the same package, nothing new.
  await press(panel.getByTestId('motion-package-export'))
  await expect(page.getByText('Door_Knock revision 1 already holds these choices; nothing new was made.')).toBeVisible()
  await expect(panel.getByTestId('motion-package-list').locator('> li')).toHaveCount(1)

  // A changed kind is a changed package: revision 2, beside revision 1.
  await panel.getByTestId('motion-package-kind-knock').selectOption('fx')
  await press(panel.getByTestId('motion-package-export'))
  const second = panel.getByTestId('motion-package-2')
  await expect(second).toHaveAttribute('data-state', 'Completed', { timeout: 60_000 })
  await expect(second).toContainText(`knock: Effects at ${at.knock}`)
  const manifest2 = (await second.getAttribute('data-manifest'))!
  expect(manifest2).not.toBe(manifest1)
  await expect(first).toHaveAttribute('data-manifest', manifest1)
  await expect(panel.getByTestId('motion-package-list').locator('> li')).toHaveCount(2)
  await expect(panel.getByTestId('motion-package-list').locator('> li').first()).toHaveAttribute('data-package-id', /-r2$/)
  await shoot('g02-04-revision-2', panel.getByTestId('motion-package-list'))

  // Download revision 1: by keyboard on the desktop, by touch on the tablet.
  const link = first.getByTestId('motion-package-download-1')
  await expect(link).toHaveText('Download package')
  const packageId = (await first.getAttribute('data-package-id'))!
  const downloading = page.waitForEvent('download')
  if (tablet) await link.tap()
  else { await link.focus(); await page.keyboard.press('Enter') }
  const download = await downloading
  expect(download.suggestedFilename()).toBe(`${packageId}.zip`)
  const zip = readFileSync((await download.path())!)
  const exports = await (await page.request.get(`/api/motion-candidates/${attemptId}/motion-packages`)).json() as { packages: MotionPackage[] }
  const recorded = exports.packages.find(item => item.revision === 1)!
  expect(zipEntries(zip)).toEqual(recorded.files.map(file => `${packageId}/${file.path}`).sort())
  // The same bytes every time.
  const again = await page.request.get(`/api/motion-packages/${recorded.id}/download`)
  expect(again.headers()['content-type']).toContain('application/zip')
  expect(sha(await again.body())).toBe(sha(zip))
  if (evidence) await download.saveAs(`${evidence}/${packageId}-${testInfo.project.name}.zip`)

  // Reload: both revisions are as they were.
  await openActor()
  await expect(panel.getByTestId('motion-package-1')).toHaveAttribute('data-manifest', manifest1)
  await expect(panel.getByTestId('motion-package-2')).toHaveAttribute('data-manifest', manifest2)
  await expect(panel.getByTestId('motion-package-kind-knock')).toHaveValue('fx')
  await shoot('g02-05-reopened')

  // Nothing the browser was told names a folder on the server.
  expect(told.length).toBeGreaterThan(3)
  for (const body of told) {
    expect(body).not.toMatch(/[A-Za-z]:\\\\/)
    expect(body).not.toMatch(/\/(Users|home|tmp)\//)
    expect(body).not.toContain('motion-packages\\\\')
  }
  expect(foreign).toEqual([])
  verifyConsole()
})
