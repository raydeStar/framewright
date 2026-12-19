import { expect, test, type Locator, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { refusedByNavigation } from './navigationRefusals'

/**
 * P02 · an actor's performance, by hand, in the real application
 * (docs/goals/directed-performance.md, section 5).
 *
 * HALL-010: an actor plays "Step forward" next to a door. The artist turns the
 * clip into a performance from the Motion inspector without any assistant:
 * four beats (grip 42, knock 48, release 60, rear foot plant 82 at 24 fps
 * over 120 frames), the right hand held on the door's handle from 42 to 60,
 * then Save. The journey reopens it, moves the knock from the keyboard,
 * undoes that as a new revision, is refused a save made on a revision that is
 * no longer the newest, locks timing, is refused a scene save that would
 * retime the clip, and opens the same performance in a project restored from
 * the working package. On the tablet every button is tapped.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type Revision = { revision: number; kind: string; restoresRevision: number | null; changes: string[]; payloadHash: string }
type Performance = {
  id: string | null; revision: number; source: string; payloadHash: string | null; undoRestores: number | null
  payload: { durationFrames: number; events: { name: string; frame: number }[]; contacts: { effector: string; propInstanceId: string; localTarget: number[]; startFrame: number; endFrame: number; toleranceMm: number }[]; locks: Record<string, boolean>; rationale: string }
  history: Revision[]
}

const fixture = (name: string) => fileURLToPath(new URL(`../../../fixtures/glb/${name}`, import.meta.url))
const headers = { 'X-Storyboard-Studio': '1' }
const evidence = process.env.P02_EVIDENCE_DIR

function failOnConsoleErrors(page: Page) {
  const errors: string[] = []
  // Each save makes the server announce a change and the library refreshes itself shortly after, so a reload can
  // land as a refresh starts; WebKit then refuses those reads from the outgoing page. That refusal alone is no error.
  const refused = refusedByNavigation(page)
  page.on('console', message => {
    // A refused save is an HTTP 409 or 400 the panel reports; the browser logs the response too.
    if (message.type() === 'error' && !/status of (409|400)/.test(message.text())) errors.push(message.text())
  })
  page.on('pageerror', error => { if (!refused(error)) errors.push(error.message) })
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

// Put the shared server back however the journey ends.
let restore: (() => Promise<void>) | undefined
test.afterEach(async () => {
  const pending = restore
  restore = undefined
  await pending?.()
})

test('P02 · a performance is made, reopened, retimed, undone, refused when stale, locked and restored from a package, by hand', async ({ page }, testInfo) => {
  test.setTimeout(180_000)
  const verifyConsole = failOnConsoleErrors(page)
  const tablet = testInfo.project.name === 'tablet'
  // Touch on the tablet, the mouse on the desktop: the same controls either way.
  const press = (target: Locator) => tablet ? target.tap() : target.click()
  const panel = page.getByTestId('scene-performance')
  const shoot = async (name: string) => {
    const path = testInfo.outputPath(`${name}.png`)
    await page.screenshot({ path, fullPage: false })
    if (evidence) {
      await page.screenshot({ path: `${evidence}/${name}-${testInfo.project.name}.png`, fullPage: false })
      const track = panel.getByTestId('performance-track')
      if (await track.count()) {
        await track.evaluate(node => node.scrollIntoView({ block: 'start' }))
        await page.screenshot({ path: `${evidence}/${name}-${testInfo.project.name}-track.png`, fullPage: false })
      }
    }
  }
  const label = `p02-${testInfo.project.name}`
  const projectName = `P02 performance ${testInfo.project.name}`
  const original = ((await (await page.request.get('/api/projects')).json()) as ProjectRow[]).find(project => project.isActive)!
  const created = await (await page.request.post('/api/projects', { headers, data: {
    name: projectName, production: projectName, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1280, deliveryHeight: 720,
  } })).json() as ProjectRow
  let importedProject: string | undefined
  restore = async () => {
    await page.request.post(`/api/projects/${original.id}/activate`, { headers })
    const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
    for (const project of projects.filter(item => item.id === created.id || item.id === importedProject || item.name === projectName))
      await page.request.delete(`/api/projects/${project.id}?acceptRatifiedLoss=true`, { headers })
  }
  await page.request.post(`/api/projects/${created.id}/activate`, { headers })

  const figure = await importModel(page, fixture('rigged-figure.glb'), `${label}-figure`)
  const clips = await importModel(page, fixture('clip-arm-raise.glb'), `${label}-clips`)
  const scene = await (await page.request.post('/api/scenes', { headers, data: { name: 'HALL-010' } })).json() as { id: string }
  const actorId = crypto.randomUUID()
  const doorId = crypto.randomUUID()
  const camera = { yaw: 0.6, pitch: 0.2, distance: 6, target: [0.3, 1, 0.4], fieldOfView: 40 }
  const sceneBody = (version: number, clipStart = 0) => ({
    expectedVersion: version, name: 'HALL-010', camera,
    environment: { keyIntensity: 2.2, keyYaw: 0.8, keyPitch: 0.9, ambientIntensity: 1.4 },
    instances: [
      { id: actorId, assetId: figure, name: 'Hall actor', position: [0, 0, 0], rotation: [0, 0, 0], scale: [1, 1, 1],
        clip: { clipAssetId: clips, clipName: 'Step forward', start: clipStart, end: 2, speed: 1, time: clipStart, loop: false, rootMotion: 'Hold', motionVersion: 2 } },
      { id: doorId, assetId: null, name: 'Door', position: [0.6, 0, 0.8], rotation: [0, 0, 0], scale: [1, 1, 1],
        placeholder: { shape: 'Box', size: [0.9, 2.0, 0.05] } },
    ],
  })
  const built = await page.request.put(`/api/scenes/${scene.id}`, { headers, data: sceneBody(1) })
  expect(built.ok(), await built.text()).toBe(true)
  const performanceUrl = `/api/scenes/${scene.id}/instances/${actorId}/performance`
  const stored = async (sceneId = scene.id, instanceId = actorId) =>
    (await (await page.request.get(`/api/scenes/${sceneId}/instances/${instanceId}/performance`)).json()) as Performance

  const status = page.getByTestId('performance-status')
  const sheet = page.getByTestId('performance-sheet')
  const openActor = async (sceneId: string) => {
    await page.goto('/')
    await page.getByRole('button', { name: 'Scene', exact: true }).click()
    const picker = page.getByLabel('Open scene')
    if (await picker.isVisible()) await picker.selectOption(sceneId)
    await press(page.getByTestId('scene-objects').getByRole('button', { name: /^Hall actor/ }))
    await expect(panel).toBeVisible()
    await panel.scrollIntoViewIfNeeded()
  }
  const beatFrame = (name: string) => sheet.getByLabel(`${name} frame`, { exact: true })

  // The clip opens as a read-only single span and nothing is written by looking.
  await openActor(scene.id)
  await expect(status).toHaveText('No performance yet · the clip plays as one span')
  expect((await stored()).source).toBe('Clip binding')
  await press(panel.getByTestId('performance-start'))
  await expect(status).toHaveText('New performance · not saved yet')

  // Four beats from the timing sheet, the hand on the handle, a note.
  await panel.getByLabel('Performance length in frames').fill('120')
  const beats: [string, number][] = [['Grip', 42], ['Knock', 48], ['Release', 60], ['Rear foot plant', 82]]
  for (const [index, [name, frame]] of beats.entries()) {
    await press(panel.getByTestId('performance-add-beat'))
    await sheet.getByLabel(`Beat ${index + 1} name`).fill(name)
    await beatFrame(name).fill(String(frame))
  }
  await press(panel.getByTestId('performance-add-contact'))
  const contact = panel.getByTestId('performance-contacts')
  await expect(contact.getByLabel('Contact holds')).toHaveValue(doorId)
  await expect(contact.getByLabel('Contact held by')).toHaveValue('RightHand')
  await contact.getByLabel('Contact point X').fill('-0.35')
  await contact.getByLabel('Contact point Y').fill('1')
  await contact.getByLabel('Contact point Z').fill('0.03')
  await contact.getByLabel('Contact from frame').fill('42')
  await contact.getByLabel('Contact to frame').fill('60')
  await contact.getByLabel('Contact tolerance').fill('10')
  await panel.getByLabel('Performance note').fill('The knock stops the reach.')
  await expect(panel.getByTestId('performance-problems')).toHaveCount(0)

  // The pins sit apart, in frame order, big enough to press.
  const pins = panel.getByTestId('performance-track').locator('.performance-pin')
  await expect(pins).toHaveCount(4)
  const boxes = await pins.evaluateAll(nodes => nodes.map(node => {
    const box = node.getBoundingClientRect()
    return { name: node.textContent, frame: Number((node as HTMLElement).dataset.frame), x: box.x, y: box.y, width: box.width, height: box.height }
  }))
  for (let a = 0; a < boxes.length; a++) {
    expect(boxes[a].height, `${boxes[a].name} pin height`).toBeGreaterThanOrEqual(tablet ? 36 : 24)
    for (let b = a + 1; b < boxes.length; b++) {
      const overlap = boxes[a].x < boxes[b].x + boxes[b].width && boxes[b].x < boxes[a].x + boxes[a].width
        && boxes[a].y < boxes[b].y + boxes[b].height && boxes[b].y < boxes[a].y + boxes[a].height
      expect(overlap, `${boxes[a].name} and ${boxes[b].name} pins overlap`).toBe(false)
    }
  }
  const centres = boxes.map(box => box.x + box.width / 2)
  expect([...centres].sort((a, b) => a - b)).toEqual(centres)
  // The panel scrolls inside the inspector; nothing in it may stretch the page, which would let
  // scrolling to the track push the whole studio, tab bar and all, off the top of the screen.
  await panel.getByTestId('performance-track').evaluate(node => node.scrollIntoView({ block: 'start' }))
  const layout = await page.evaluate(() => { const root = document.getElementById('root')!; return { overflow: root.scrollHeight - root.clientHeight, scrolled: root.scrollTop } })
  expect(layout.overflow, 'the page is taller than the screen').toBeLessThanOrEqual(1)
  expect(layout.scrolled, 'the page scrolled instead of the inspector').toBeLessThanOrEqual(1)
  await shoot('p02-before-save')

  await press(panel.getByTestId('performance-save'))
  await expect(status).toHaveText('Revision 1 · saved')
  const first = await stored()
  expect(first.source).toBe('Performance')
  expect(first.payload.events.map(event => [event.name, event.frame])).toEqual(beats)
  expect(first.payload.contacts).toEqual([expect.objectContaining({ effector: 'RightHand', propInstanceId: doorId, localTarget: [-0.35, 1, 0.03], startFrame: 42, endFrame: 60, toleranceMm: 10 })])
  expect(first.payload.durationFrames).toBe(120)
  expect(first.history.map(item => item.changes[0])).toEqual(['First revision, made from the clip binding.'])

  // Reopened from a fresh page load, it is the same performance.
  await page.reload()
  await openActor(scene.id)
  await expect(status).toHaveText('Revision 1 · saved')
  for (const [name, frame] of beats) await expect(beatFrame(name)).toHaveValue(String(frame))
  await expect(contact.getByLabel('Contact point X')).toHaveValue('-0.35')
  await expect(contact.getByLabel('Contact to frame')).toHaveValue('60')
  await expect(panel.getByTestId('performance-undo')).toBeDisabled()

  // An unsaved change waits while the door is selected, and the scene asks before it is discarded.
  await beatFrame('Release').fill('61')
  await press(page.getByTestId('scene-objects').getByRole('button', { name: /^Door/ }))
  await expect(panel).toHaveCount(0)
  await press(page.getByTestId('scene-objects').getByRole('button', { name: /^Hall actor/ }))
  await expect(beatFrame('Release')).toHaveValue('61')
  await expect(status).toHaveText('Revision 1 · unsaved changes')
  await press(page.getByRole('button', { name: 'New scene' }))
  const confirm = page.getByTestId('confirm-dialog')
  await expect(confirm).toContainText('Discard the unsaved performance?')
  await press(confirm.getByRole('button', { name: 'Keep editing' }))
  await expect(confirm).toHaveCount(0)
  await expect(beatFrame('Release')).toHaveValue('61')
  await press(panel.getByRole('button', { name: 'Discard changes' }))
  await expect(status).toHaveText('Revision 1 · saved')
  await expect(beatFrame('Release')).toHaveValue('60')

  // Move the knock two frames from the keyboard, on its pin, and save that one change.
  const knock = pins.filter({ hasText: 'Knock' })
  await knock.focus()
  await page.keyboard.press('ArrowRight')
  await page.keyboard.press('ArrowRight')
  await expect(beatFrame('Knock')).toHaveValue('50')
  await expect(knock).toBeFocused()
  await expect(status).toHaveText('Revision 1 · unsaved changes')
  await press(panel.getByTestId('performance-save'))
  await expect(status).toHaveText('Revision 2 · saved')
  const moved = await stored()
  expect(moved.history[0].changes).toEqual(['Knock: frame 48 → 50.'])
  await press(panel.getByTestId('performance-history').locator('summary'))
  await expect(panel.getByTestId('performance-history')).toContainText('Knock: frame 48 → 50.')

  // Undo writes revision 3 with revision 1's content; revisions 1 and 2 stay as they were.
  await expect(panel.getByTestId('performance-undo')).toHaveText('Undo · restore revision 1')
  await press(panel.getByTestId('performance-undo'))
  await expect(status).toHaveText('Revision 3 · saved')
  await expect(beatFrame('Knock')).toHaveValue('48')
  const undone = await stored()
  expect(undone.payloadHash).toBe(first.payloadHash)
  expect(undone.history.map(item => [item.revision, item.kind, item.restoresRevision, item.payloadHash])).toEqual([
    [3, 'Undo', 1, first.payloadHash], [2, 'Save', null, moved.payloadHash], [1, 'Save', null, first.payloadHash],
  ])
  await shoot('p02-after-undo')

  // Someone else saves revision 4 while this page still shows revision 3.
  const elsewhere = await page.request.put(performanceUrl, { headers, data: {
    expectedSceneVersion: 2, expectedRevision: 3, idempotencyKey: `${label}-elsewhere`,
    payload: { ...undone.payload, rationale: 'Saved from another window.' },
  } })
  expect(elsewhere.ok(), await elsewhere.text()).toBe(true)
  await beatFrame('Knock').fill('49')
  await press(panel.getByTestId('performance-save'))
  await expect(panel.getByTestId('performance-error')).toContainText('This performance is now revision 4')
  expect((await stored()).revision).toBe(4)
  expect((await stored()).payload.events.find(event => event.name === 'Knock')!.frame).toBe(48)
  await shoot('p02-stale-refused')
  // Reopening shows revision 4 as it was saved: the refused draft is not laid over it.
  await press(panel.getByTestId('performance-reopen'))
  await expect(status).toHaveText('Revision 4 · saved')
  await expect(beatFrame('Knock')).toHaveValue('48')
  await expect(panel.getByLabel('Performance note')).toHaveValue('Saved from another window.')
  await expect(panel.getByTestId('performance-error')).toHaveCount(0)

  // A draft waiting while the door is selected is not laid over a newer revision either, and it says so.
  await beatFrame('Knock').fill('47')
  await press(page.getByTestId('scene-objects').getByRole('button', { name: /^Door/ }))
  const newer = await page.request.put(performanceUrl, { headers, data: {
    expectedSceneVersion: 2, expectedRevision: 4, idempotencyKey: `${label}-newer`,
    payload: { ...(await stored()).payload, rationale: 'Saved again from another window.' },
  } })
  expect(newer.ok(), await newer.text()).toBe(true)
  await press(page.getByTestId('scene-objects').getByRole('button', { name: /^Hall actor/ }))
  await expect(panel.getByTestId('performance-error')).toContainText('Revision 5 is the newest, so they were set aside')
  await expect(status).toHaveText('Revision 5 · saved')
  await expect(beatFrame('Knock')).toHaveValue('48')
  await expect(panel.getByLabel('Performance note')).toHaveValue('Saved again from another window.')
  await press(panel.getByTestId('performance-reopen'))
  await expect(panel.getByTestId('performance-error')).toHaveCount(0)
  // So is a draft being edited when the scene is saved after another window moved the performance on.
  await beatFrame('Knock').fill('46')
  const newest = await page.request.put(performanceUrl, { headers, data: {
    expectedSceneVersion: 2, expectedRevision: 5, idempotencyKey: `${label}-newest`,
    payload: { ...(await stored()).payload, rationale: 'Saved a third time from another window.' },
  } })
  expect(newest.ok(), await newest.text()).toBe(true)
  await page.getByLabel('position X').fill('0.1')
  await press(page.getByTestId('scene-save'))
  await expect(page.getByTestId('scene-version')).toHaveText('Version 3 · saved')
  await expect(panel.getByTestId('performance-error')).toContainText('Revision 6 is the newest, so they were set aside')
  await expect(status).toHaveText('Revision 6 · saved')
  await expect(beatFrame('Knock')).toHaveValue('48')
  await press(panel.getByTestId('performance-reopen'))
  await expect(panel.getByTestId('performance-error')).toHaveCount(0)

  // Lock timing in a revision of its own; the timing controls then hold still.
  await panel.getByLabel('Lock timing').check()
  await press(panel.getByTestId('performance-save'))
  await expect(status).toHaveText('Revision 7 · saved')
  await expect(beatFrame('Knock')).toBeDisabled()
  await expect(knock).toBeDisabled()
  await expect(panel.getByTestId('performance-add-beat')).toBeDisabled()
  await expect(panel.getByLabel('Performance length in frames')).toBeDisabled()
  expect((await stored()).history[0].changes).toEqual(['Locked timing.'])

  // Timing is locked, so the scene cannot retime the clip under it either.
  const motion = page.getByTestId('scene-motion')
  await motion.getByLabel('Clip start').fill('0.5')
  await press(page.getByTestId('scene-save'))
  await expect(page.getByTestId('scene-error')).toContainText('locks its timing')
  // The performance follows the clip as the scene saved it, not the unsaved working copy.
  await expect(panel.locator('.performance-span small')).toContainText('0.00–2.00 s')
  const sceneNow = await (await page.request.get(`/api/scenes/${scene.id}`)).json() as { version: number; instances: { id: string; clip?: { start: number } | null }[] }
  expect(sceneNow.version).toBe(3)
  expect(sceneNow.instances.find(item => item.id === actorId)!.clip!.start).toBe(0)
  await page.getByTestId('scene-error').scrollIntoViewIfNeeded()
  await shoot('p02-scene-refused')

  // The working package restores the performance, its history and its lock on new IDs.
  const source = await stored()
  const pack = Buffer.from(await (await page.request.get('/api/export/working-package')).body())
  const imported = await page.request.post('/api/projects/import', {
    multipart: { file: { name: `${label}.zip`, mimeType: 'application/zip', buffer: pack } },
  })
  expect(imported.ok(), await imported.text()).toBe(true)
  importedProject = ((await imported.json()) as { projectId: string }).projectId
  await page.request.post(`/api/projects/${importedProject}/activate`, { headers })
  const copyScene = ((await (await page.request.get('/api/scenes')).json()) as { id: string; name: string }[]).find(item => item.name === 'HALL-010')!
  expect(copyScene.id).not.toBe(scene.id)
  await openActor(copyScene.id)
  await expect(status).toHaveText('Revision 7 · saved')
  for (const [name, frame] of beats) await expect(beatFrame(name)).toHaveValue(String(frame))
  await expect(panel.getByLabel('Lock timing')).toBeChecked()
  await expect(beatFrame('Knock')).toBeDisabled()
  const copyActor = ((await (await page.request.get(`/api/scenes/${copyScene.id}`)).json()) as { instances: { id: string; name: string }[] }).instances
  const copy = await stored(copyScene.id, copyActor.find(item => item.name === 'Hall actor')!.id)
  expect(copy.id).not.toBe(source.id)
  expect(copy.revision).toBe(7)
  // The original is out of reach while the copy is the active project.
  expect((await page.request.get(performanceUrl)).status()).toBe(404)
  expect(copy.history.map(item => [item.revision, item.kind, item.changes])).toEqual(source.history.map(item => [item.revision, item.kind, item.changes]))
  expect(copy.payload.contacts[0].propInstanceId).toBe(copyActor.find(item => item.name === 'Door')!.id)
  await press(panel.getByTestId('performance-history').locator('summary'))
  await panel.getByTestId('performance-history').scrollIntoViewIfNeeded()
  await shoot('p02-restored')

  verifyConsole()
})
