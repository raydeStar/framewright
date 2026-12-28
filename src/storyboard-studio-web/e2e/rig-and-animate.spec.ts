import { expect, test, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

const figure = fileURLToPath(new URL('../../../fixtures/glb/rigged-figure.glb', import.meta.url))

/** The figure as a file of its own for this run, with its skeleton or without. */
function character(name: string, skeleton: boolean) {
  const bytes = readFileSync(figure)
  const jsonLength = bytes.readUInt32LE(12)
  const document = JSON.parse(bytes.subarray(20, 20 + jsonLength).toString('utf8'))
  document.scenes[0].name = name
  if (!skeleton) {
    delete document.skins
    for (const node of document.nodes) delete node.skin
    for (const mesh of document.meshes) for (const primitive of mesh.primitives) { delete primitive.attributes.JOINTS_0; delete primitive.attributes.WEIGHTS_0 }
  }
  let json = Buffer.from(JSON.stringify(document), 'utf8')
  if (json.length % 4 !== 0) json = Buffer.concat([json, Buffer.alloc(4 - (json.length % 4), 0x20)])
  const binary = bytes.subarray(20 + jsonLength)
  const header = Buffer.alloc(20)
  header.writeUInt32LE(0x46546c67, 0)
  header.writeUInt32LE(2, 4)
  header.writeUInt32LE(20 + json.length + binary.length, 8)
  header.writeUInt32LE(json.length, 12)
  header.writeUInt32LE(0x4e4f534a, 16)
  return Buffer.concat([header, json, binary])
}

async function add(page: Page, name: string, skeleton = true) {
  const answer = await page.request.post('/api/assets/models', {
    headers: { 'X-Storyboard-Studio': '1' },
    multipart: { file: { name: `${name}.glb`, mimeType: 'model/gltf-binary', buffer: character(name, skeleton) } },
  })
  expect(answer.ok(), await answer.text()).toBe(true)
  return (await answer.json() as { id: string }).id
}

function watchErrors(page: Page) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => expect(errors).toEqual([])
}

const stage = (page: Page) => page.getByTestId('character-stage')
const place = async (page: Page, part: string) => stage(page).evaluate((element, part) => ((element as HTMLElement).dataset[part] ?? '').split(',').map(Number), part)
const open = async (page: Page, name: string) => {
  await page.getByRole('navigation').getByRole('button', { name: 'Animate', exact: true }).click()
  await page.getByTestId('animate-character').filter({ hasText: name }).click()
}

test('a character is picked, bent through a test pose, given a motion by hand, and the motion is still there after a reload', async ({ page }, testInfo) => {
  test.setTimeout(90_000)
  const clean = watchErrors(page)
  const name = `mover-${testInfo.project.name}`
  const id = await add(page, name)
  await page.goto('/')
  await open(page, name)
  await expect(page).toHaveURL(new RegExp(`/animate/${id}$`))
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')
  await expect.poll(async () => (await place(page, 'hips'))[1]).toBeGreaterThan(0.5)
  const standing = await place(page, 'hips')

  // A test pose is laid onto the character itself, not only listed.
  await page.getByTestId('pose-squat').click()
  await expect.poll(async () => (await place(page, 'hips'))[1]).toBeLessThan(standing[1] - 0.15)
  await expect(page.getByTestId('rig-check')).toContainText('m tall')

  // A stock walk plays, and lifts a foot.
  await page.getByTestId('motion-walk').click()
  await expect(page.getByTestId('character-play')).toHaveText('Pause')
  const highest = await page.evaluate(async () => {
    const element = document.querySelector<HTMLElement>('[data-testid=character-stage]')!
    let top = 0
    for (let at = 0; at < 60; at++) { top = Math.max(top, Number(element.dataset.leftFoot!.split(',')[1])); await new Promise(done => setTimeout(done, 40)) }
    return top
  })
  await page.getByTestId('character-play').click()
  await page.getByTestId('pose-squat').click()
  await expect.poll(async () => Number(await stage(page).getAttribute('data-time'))).toBe(0)
  expect(highest).toBeGreaterThan((await place(page, 'leftFoot'))[1] + 0.05)

  // Make a motion: half way along, a hand is dragged up and the hips are nudged down by keyboard.
  await page.getByTestId('motion-new').click()
  await page.getByTestId('motion-name').fill(`Hello ${name}`)
  await page.getByTestId('character-time').fill('1')
  await expect(page.getByTestId('motion-key')).toContainText('Between keys')
  await expect(page.getByTestId('grip-leftHand')).toBeVisible()
  const before = await place(page, 'leftHand')
  // The character is on screen while it is being changed, on an upright tablet too.
  await expect(page.getByTestId('grip-leftHand')).toBeInViewport()
  const grip = (await page.getByTestId('grip-leftHand').boundingBox())!
  await page.waitForTimeout(400)
  await page.mouse.move(grip.x + 22, grip.y + 22)
  await page.mouse.down()
  await page.mouse.move(grip.x + 22, grip.y - 30, { steps: 6 })
  await page.mouse.move(grip.x + 22, grip.y - 70, { steps: 6 })
  await page.mouse.up()
  await expect.poll(async () => (await place(page, 'leftHand'))[1]).toBeGreaterThan(before[1] + 0.1)
  await expect(page.getByTestId('motion-key')).toContainText('Key 2 of 2')
  const raised = await place(page, 'leftHand')
  await page.getByTestId('grip-hips').focus()
  await page.keyboard.press('Shift+ArrowDown')
  await expect.poll(async () => (await place(page, 'hips'))[1]).toBeLessThan(standing[1] - 0.03)
  await expect(page.getByRole('button', { name: 'Undo' })).toBeEnabled()

  // Undo and redo step through whole changes.
  await expect.poll(async () => (await page.request.get(`/api/characters/${id}`)).ok()).toBe(true)
  await page.waitForTimeout(700)
  await page.getByRole('button', { name: 'Undo' }).click()
  await expect.poll(async () => Math.abs((await place(page, 'hips'))[1] - standing[1])).toBeLessThan(0.005)
  await page.getByRole('button', { name: 'Redo' }).click()
  await expect.poll(async () => (await place(page, 'hips'))[1]).toBeLessThan(standing[1] - 0.03)

  // Unsaved work outlives a reload.
  await page.reload()
  await expect(page.getByTestId('motion-name')).toHaveValue(`Hello ${name}`)
  // Brought back, it is still work that would be lost, so letting go of it is asked about.
  let asked = ''
  page.once('dialog', dialog => { asked = dialog.message(); void dialog.dismiss() })
  await page.getByTestId('motion-leave').click()
  expect(asked).toContain('Discard')
  await expect(page.getByTestId('motion-name')).toHaveValue(`Hello ${name}`)
  await page.getByTestId('motion-save').click()
  await expect(page.getByTestId('motion-save')).toHaveText('Saved')
  await page.getByTestId('motion-leave').click()

  // Saved, it is an ordinary clip on this skeleton, and it opens again as the same key poses.
  await page.reload()
  const saved = page.getByTestId('saved-motion').filter({ hasText: `Hello ${name}` })
  await expect(saved).toContainText('Made here')
  await saved.getByRole('button', { name: 'Edit' }).click()
  await page.getByRole('button', { name: 'Key 2 at 1.00 s' }).click()
  await expect(page.getByTestId('motion-key')).toContainText('Key 2 of 2')
  await expect.poll(async () => Math.abs((await place(page, 'leftHand'))[0] - raised[0])).toBeLessThan(0.02)
  const kept = await (await page.request.get(`/api/characters/${id}`)).json() as { clips: { name: string; script?: { keys: unknown[] } }[] }
  // The other figures in this studio share the skeleton, so their motions are listed here as well.
  const mine = kept.clips.filter(clip => clip.name === `Hello ${name}`)
  expect(mine).toHaveLength(1)
  expect(mine[0].script?.keys).toHaveLength(2)

  // The picture an assistant would look at is one press away.
  await page.getByTestId('character-sheet').click()
  await expect.poll(() => page.getByTestId('sheet-image').evaluate(image => (image as HTMLImageElement).naturalWidth)).toBeGreaterThan(300)
  await page.screenshot({ path: testInfo.outputPath('sheet.png') })
  await page.keyboard.press('Escape')
  await page.screenshot({ path: testInfo.outputPath('editor.png') })
  clean()
})

test('a character with no skeleton is rigged here, tested, and put to use by a person', async ({ page }, testInfo) => {
  test.setTimeout(90_000)
  const clean = watchErrors(page)
  const name = `statue-${testInfo.project.name}`
  const id = await add(page, name, false)
  await page.goto('/')
  await open(page, name)
  await expect(page.getByTestId('rig-start')).toBeEnabled()
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')
  // With no skeleton to measure, the whole character is still in frame.
  await expect.poll(async () => Number(await stage(page).getAttribute('data-fills'))).toBeGreaterThan(0.4)
  expect(Number(await stage(page).getAttribute('data-fills'))).toBeLessThan(1)
  await page.screenshot({ path: testInfo.outputPath('unrigged.png'), fullPage: true })
  await page.getByTestId('rig-start').click()

  // The rigged version opens by itself, and waits for a verdict.
  await expect(page.getByTestId('rig-decision')).toBeVisible({ timeout: 45_000 })
  const rigged = page.url().split('/').at(-1)!
  expect(rigged).not.toBe(id)
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')
  const inUse = async () => (await (await page.request.get('/api/characters')).json() as { assetId: string; isCurrentRevision: boolean }[]).find(item => item.assetId === rigged)?.isCurrentRevision
  expect(await inUse()).toBe(false)
  await page.getByTestId('rig-accept').click()
  await expect(page.getByTestId('rig-decision')).toHaveCount(0)
  expect(await inUse()).toBe(true)
  clean()
})

test('coming back while a rig is being made finds it, and a rig that was stopped says so', async ({ page }, testInfo) => {
  const name = `waiting-${testInfo.project.name}`
  const id = await add(page, name, false)
  const job = '11111111-2222-4333-8444-555555555555'
  let state = 'Running'
  let lost = 1
  await page.route(`**/api/characters/${id}`, async route => {
    const answer = await route.fetch()
    await route.fulfill({ response: answer, json: { ...await answer.json(), rigJobId: job } })
  })
  await page.route(`**/api/jobs/${job}`, route => lost-- > 0 ? route.abort()
    : route.fulfill({ json: { id: job, kind: 'Rig', state, phase: 'Finding the joints', progress: 40 } }))
  await page.goto(`/animate/${id}`)
  await expect(page.getByTestId('rig-start')).toBeDisabled()
  await expect(page.getByTestId('rig-start')).toHaveText('Rigging…')
  // One lost answer does not lose the rig.
  await expect(page.getByTestId('rig-maker').getByRole('status')).toHaveText('Finding the joints')
  state = 'Cancelled'
  await expect(page.getByTestId('rig-maker').getByRole('alert')).toContainText('stopped')
  await expect(page.getByTestId('rig-start')).toBeEnabled()
})

test('Back and Forward move between characters, and an assistant\'s motion appears without a reload', async ({ page }, testInfo) => {
  const clean = watchErrors(page)
  const [one, two] = [`first-${testInfo.project.name}`, `second-${testInfo.project.name}`]
  const [first, second] = [await add(page, one), await add(page, two)]
  await page.goto(`/animate/${first}`)
  await expect(page.getByRole('heading', { name: one })).toBeVisible()
  await page.getByTestId('animate-character').filter({ hasText: two }).click()
  await expect(page).toHaveURL(new RegExp(`${second}$`))
  await page.goBack()
  await expect(page.getByRole('heading', { name: one })).toBeVisible()
  await page.goForward()
  await expect(page.getByRole('heading', { name: two })).toBeVisible()
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')

  const call = await page.request.post('/mcp', {
    headers: { Accept: 'application/json, text/event-stream', 'Content-Type': 'application/json' },
    data: { jsonrpc: '2.0', id: 1, method: 'tools/call', params: { name: 'save_character_motion', arguments: { character: second, name: `Nod for ${two}`, script: { duration: 1, loop: false, keys: [{ time: 0, pose: {} }, { time: 1, pose: { head: [25, 0, 0] } }] } } } },
  })
  expect(call.ok(), await call.text()).toBe(true)
  await expect(page.getByTestId('saved-motion').filter({ hasText: `Nod for ${two}` })).toContainText('Made by the assistant', { timeout: 12_000 })
  clean()
})
