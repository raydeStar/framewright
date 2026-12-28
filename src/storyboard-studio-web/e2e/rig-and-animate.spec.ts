import { expect, test, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

const figure = fileURLToPath(new URL('../../../fixtures/glb/rigged-figure.glb', import.meta.url))

const COMPILER_NAMES: Record<string, string> = {
  Hips: 'pelvis', Spine: 'spine_01', Chest: 'spine_05', Neck: 'neck_01', Head: 'head',
  ...Object.fromEntries([['Left', 'l'], ['Right', 'r']].flatMap(([side, end]) => Object.entries({ UpperArm: 'upperarm', LowerArm: 'lowerarm', Hand: 'hand', UpperLeg: 'thigh', LowerLeg: 'calf', Foot: 'foot' }).map(([part, bone]) => [`${side}${part}`, `${bone}_${end}`]))),
}

/**
 * One more joint ahead of the hips that hangs from nothing, as the compiler's
 * skeletons have. A scene reads travel from the first such bone, not the hips.
 */
function withFootRoot(bytes: Buffer) {
  const jsonLength = bytes.readUInt32LE(12)
  const document = JSON.parse(bytes.subarray(20, 20 + jsonLength).toString('utf8'))
  let binary = Buffer.from(bytes.subarray(28 + jsonLength))
  const skin = document.skins[0]
  const start = (accessor: number) => document.bufferViews[document.accessors[accessor].bufferView].byteOffset as number
  const joints = document.meshes[0].primitives[0].attributes.JOINTS_0
  for (let at = 0; at < document.accessors[joints].count * 4; at++) {
    const place = start(joints) + at * 2
    binary.writeUInt16LE(binary.readUInt16LE(place) + 1, place)
  }
  const { count } = document.accessors[skin.inverseBindMatrices]
  const own = Buffer.alloc(64)
  for (const at of [0, 5, 10, 15]) own.writeFloatLE(1, at * 4)
  const matrices = Buffer.concat([own, binary.subarray(start(skin.inverseBindMatrices), start(skin.inverseBindMatrices) + count * 64)])
  document.bufferViews.push({ buffer: 0, byteOffset: binary.length, byteLength: matrices.length })
  document.accessors.push({ bufferView: document.bufferViews.length - 1, componentType: 5126, count: count + 1, type: 'MAT4' })
  binary = Buffer.concat([binary, matrices])
  document.buffers[0].byteLength = binary.length
  skin.inverseBindMatrices = document.accessors.length - 1
  delete skin.skeleton
  skin.joints.unshift(document.nodes.length)
  document.scenes[0].nodes.push(document.nodes.length)
  document.nodes.push({ name: 'ik_foot_root' })
  return pack(document, binary)
}

function pack(document: unknown, content: Buffer) {
  let json = Buffer.from(JSON.stringify(document), 'utf8')
  if (json.length % 4 !== 0) json = Buffer.concat([json, Buffer.alloc(4 - (json.length % 4), 0x20)])
  const [header, chunk] = [Buffer.alloc(20), Buffer.alloc(8)]
  header.writeUInt32LE(0x46546c67, 0)
  header.writeUInt32LE(2, 4)
  header.writeUInt32LE(28 + json.length + content.length, 8)
  header.writeUInt32LE(json.length, 12)
  header.writeUInt32LE(0x4e4f534a, 16)
  chunk.writeUInt32LE(content.length, 0)
  chunk.writeUInt32LE(0x004e4942, 4)
  return Buffer.concat([header, json, chunk, content])
}

/** The figure as a file of its own for this run, with its skeleton or without, or with it under the names the compiler gives. */
function character(name: string, skeleton: boolean | 'compiler') {
  const bytes = readFileSync(figure)
  const jsonLength = bytes.readUInt32LE(12)
  const document = JSON.parse(bytes.subarray(20, 20 + jsonLength).toString('utf8'))
  document.scenes[0].name = name
  if (skeleton === 'compiler') for (const node of document.nodes) node.name = COMPILER_NAMES[node.name] ?? node.name
  if (!skeleton) {
    delete document.skins
    for (const node of document.nodes) delete node.skin
    for (const mesh of document.meshes) for (const primitive of mesh.primitives) { delete primitive.attributes.JOINTS_0; delete primitive.attributes.WEIGHTS_0 }
  }
  return pack(document, bytes.subarray(28 + jsonLength))
}

async function add(page: Page, name: string, skeleton: boolean | 'compiler' = true, change = (bytes: Buffer) => bytes) {
  const answer = await page.request.post('/api/assets/models', {
    headers: { 'X-Storyboard-Studio': '1' },
    multipart: { file: { name: `${name}.glb`, mimeType: 'model/gltf-binary', buffer: change(character(name, skeleton)) } },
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

for (const skeleton of ['with its hips first', 'with a bone ahead of its hips']) test(`a stock walk is followed on its way, copied, and carries a character ${skeleton} across a scene`, async ({ page }, testInfo) => {
  const known = skeleton === 'with its hips first'
  test.setTimeout(90_000)
  const clean = watchErrors(page)
  const name = `${known ? 'walker' : 'stroller'}-${testInfo.project.name}`
  await add(page, name, true, known ? undefined : withFootRoot)
  await page.goto('/')
  await open(page, name)
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')

  // It goes somewhere, and the view goes with it: the hips cross the ground and stay in the middle of the picture.
  await page.getByTestId('motion-jogging').click()
  await expect(page.getByTestId('character-play')).toHaveText('Pause')
  const seen = await stage(page).evaluate(async node => {
    const { dataset } = node as HTMLElement
    const [far, apart]: number[][] = [[], []]
    for (let at = 0; at < 50; at++) {
      const [hips, view] = [Number(dataset.hips!.split(',')[2]), Number((dataset.followed ?? '0,0').split(',')[1])]
      far.push(hips)
      apart.push(Math.abs(hips - view))
      await new Promise(done => setTimeout(done, 40))
    }
    return { far: Math.max(...far) - Math.min(...far), apart: Math.max(...apart) }
  })
  expect(seen.far).toBeGreaterThan(1)
  expect(seen.apart).toBeLessThan(0.01)
  await page.getByTestId('motion-walk-to-jog').click()
  await expect(page.getByTestId('motion-check')).toContainText('Nothing slides')
  await page.getByTestId('character-play').click()
  await page.getByTestId('character-time').fill('3.3')
  await expect.poll(async () => (await place(page, 'hips'))[2]).toBeGreaterThan(4)
  await page.screenshot({ path: testInfo.outputPath('followed.png') })
  // Seen from another side, it is still the character that is looked at.
  await page.getByRole('button', { name: 'Left', exact: true }).click()
  await page.screenshot({ path: testInfo.outputPath('followed-left.png') })
  // Back at rest, so is the view.
  await page.getByRole('button', { name: 'At rest' }).click()
  await expect.poll(() => stage(page).getAttribute('data-followed')).toBe('0.000,0.000')

  // A copy is the artist's own. Turning looping off and on does not send it back to where it began.
  await page.getByRole('listitem').filter({ has: page.getByTestId('motion-walking') }).getByRole('button', { name: 'Copy' }).click()
  await page.getByTestId('motion-name').fill(`Stroll ${name}`)
  // At its last step it is a stride from where it stood, and still moved a little at a time.
  await page.getByRole('button', { name: 'Left', exact: true }).click()
  await page.getByTestId('character-time').fill('1.06')
  await page.getByRole('button', { name: /^Key \d+ at 1\.07 s$/ }).click()
  await expect.poll(async () => (await place(page, 'hips'))[2]).toBeGreaterThan(1)
  const strode = (await place(page, 'hips'))[2]
  await page.getByLabel(/^Hips: Forward/).focus()
  await page.keyboard.press('ArrowLeft')
  await expect.poll(async () => (await place(page, 'hips'))[2]).toBeLessThan(strode - 0.002)
  expect((await place(page, 'hips'))[2]).toBeGreaterThan(strode - 0.04)
  // Held still in the middle of a drag, long enough to be worked out, the hips stay under the finger.
  await page.waitForTimeout(600)
  const grip = (await page.getByTestId('grip-hips').boundingBox())!
  const [gripX, gripY] = [grip.x + grip.width / 2, grip.y + grip.height / 2]
  const held = (await place(page, 'hips'))[2]
  await page.mouse.move(gripX, gripY)
  await page.mouse.down()
  await page.mouse.move(gripX + 40, gripY, { steps: 5 })
  await expect.poll(async () => Math.abs((await place(page, 'hips'))[2] - held)).toBeGreaterThan(0.04)
  await page.waitForTimeout(900)
  const paused = (await place(page, 'hips'))[2]
  await page.mouse.move(gripX + 41, gripY)
  await page.waitForTimeout(900)
  expect(Math.abs((await place(page, 'hips'))[2] - paused)).toBeLessThan(0.02)
  await page.mouse.up()
  await expect.poll(async () => Math.abs((await place(page, 'hips'))[2] - (await place(page, 'followed'))[1])).toBeLessThan(0.02)
  const undo = page.getByRole('button', { name: 'Undo' })
  while (await undo.isEnabled()) await undo.click()
  await expect.poll(async () => Math.abs((await place(page, 'hips'))[2] - strode)).toBeLessThan(0.002)
  await page.getByLabel('Loops').uncheck()
  await page.getByLabel('Loops').check()
  await page.getByTestId('motion-save').click()
  await expect(page.getByTestId('motion-save')).toHaveText('Saved')
  await page.getByTestId('motion-leave').click()
  await expect(page.getByTestId('motion-check')).toContainText('Nothing slides')

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  await page.getByTestId('scene-objects').getByLabel('Add model to scene').selectOption({ label: name })
  await page.getByTestId('scene-placement').getByLabel('Object name').fill('Walker')
  const motion = page.getByTestId('scene-motion')
  await motion.getByLabel('Clip source').selectOption({ label: `Stroll ${name}` })
  await motion.getByLabel('Clip', { exact: true }).selectOption(`Stroll ${name}`)
  await motion.getByLabel('Loop').check()
  const drawn = async () => {
    const all = JSON.parse(await page.locator('[data-motion]').first().getAttribute('data-motion') ?? '{}') as Record<string, { position: number[]; bones: Record<string, number[]>; version: number }>
    return Object.values(all)[0]
  }
  await page.locator('[data-motion]').first().evaluate(node => { (node as HTMLElement).dataset.watchBones = 'Hips' })
  // On its mark, it walks where it was put, from the first time round to the last.
  await motion.getByLabel('Playback time').fill('1.5')
  await expect.poll(async () => (await drawn())?.position).toEqual([0, 0, 0])
  expect(Math.abs((await drawn()).bones.Hips[2])).toBeLessThan(0.01)
  expect((await drawn()).version).toBe(known ? 2 : 3)
  // Moving, it has gone a whole stride and part of the next, and the hips are over it and not twice as far.
  await motion.getByLabel('Root motion').selectOption('Offset')
  await expect.poll(async () => (await drawn()).position[2]).toBeGreaterThan(1.4)
  const far = await drawn()
  expect(Math.abs(far.bones.Hips[2] - far.position[2])).toBeLessThan(0.01)
  await page.screenshot({ path: testInfo.outputPath('scene-walk.png') })
  if (known) {
    await page.getByTestId('scene-save').click()
    await expect(page.getByTestId('scene-version')).toContainText('Version 2')
    const scenes = await (await page.request.get('/api/scenes')).json() as { id: string }[]
    const scene = await (await page.request.get(`/api/scenes/${scenes[0].id}`)).json() as { id: string; instances: { id: string }[] }
    const sample = await (await page.request.get(`/api/scenes/${scene.id}/instances/${scene.instances[0].id}/motion-sample?time=1.5`)).json() as { joints: { bone: string; worldPosition: number[] }[] }
    // What the service says and what is drawn are one place.
    expect(Math.abs(sample.joints.find(joint => joint.bone === 'Hips')!.worldPosition[2] - far.bones.Hips[2])).toBeLessThan(0.005)
  }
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

/** A rigged version and the version it was rigged from, as the compiler leaves them. */
async function rigged(page: Page, name: string) {
  const [plain, made] = [await add(page, name, false), await add(page, `${name} rigged`, 'compiler')]
  const stacked = await page.request.post(`/api/assets/${plain}/revisions`, { headers: { 'X-Storyboard-Studio': '1' }, data: { assetId: made } })
  expect(stacked.ok(), await stacked.text()).toBe(true)
  return { plain, made }
}

test('a joint in the wrong place is dragged to where it belongs, and the rig made from it waits beside the old one', async ({ page }, testInfo) => {
  test.setTimeout(120_000)
  const clean = watchErrors(page)
  const name = `courier-${testInfo.project.name}`
  const { made } = await rigged(page, name)
  await page.goto(`/animate/${made}`)
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')
  await page.getByTestId('pose-squat').click()
  await page.getByTestId('joints-fix').click()
  await expect(page.getByTestId('joint-fixer')).toBeVisible()
  await page.getByRole('button', { name: 'Front', exact: true }).click()
  await expect(page.getByTestId('joints-rig')).toBeDisabled()
  // It stands at rest while its joints are placed, whatever it was doing before.
  await expect.poll(async () => (await place(page, 'leftLowerLeg'))[1]).toBeCloseTo(0.47, 2)
  const [left, right, hip] = [await place(page, 'leftLowerLeg'), await place(page, 'rightLowerLeg'), await place(page, 'leftUpperLeg')]

  // Dragged up, the other knee goes with it and nothing else does.
  const grip = (await page.getByTestId('grip-leftLowerLeg').boundingBox())!
  await page.waitForTimeout(400)
  await page.mouse.move(grip.x + 22, grip.y + 22)
  await page.mouse.down()
  await page.mouse.move(grip.x + 22, grip.y + 10, { steps: 4 })
  await page.mouse.move(grip.x + 22, grip.y - 8, { steps: 4 })
  await page.mouse.up()
  await expect.poll(async () => (await place(page, 'leftLowerLeg'))[1]).toBeGreaterThan(left[1] + 0.03)
  const raised = await place(page, 'leftLowerLeg')
  expect((await place(page, 'rightLowerLeg'))[1] - right[1]).toBeCloseTo(raised[1] - left[1], 2)
  expect(await place(page, 'leftUpperLeg')).toEqual(hip)
  // Let go of, it is inside the leg and not on its skin.
  expect(Math.abs(raised[2])).toBeLessThan(0.05)
  await expect(page.getByTestId('joint-choice')).toHaveValue('leftLowerLeg')
  await expect(page.getByTestId('joint-moved')).toContainText('from where it was')
  await page.screenshot({ path: testInfo.outputPath('joints.png') })

  // One drag is one step back, and the keyboard places a joint too.
  await page.getByRole('button', { name: 'Undo' }).click()
  await expect.poll(async () => place(page, 'leftLowerLeg')).toEqual(left)
  await page.getByRole('button', { name: 'Redo' }).click()
  await page.getByTestId('grip-leftLowerLeg').focus()
  await page.keyboard.press('ArrowUp')
  await expect.poll(async () => (await place(page, 'leftLowerLeg'))[1]).toBeGreaterThan(raised[1] + 0.005)
  const wanted = await place(page, 'leftLowerLeg')

  // Left and come back to, the joints are where they were put.
  await page.reload()
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')
  await page.getByTestId('joints-fix').click()
  await expect.poll(async () => place(page, 'leftLowerLeg')).toEqual(wanted)

  // Closed without making a rig, that is said, and goes on being said while a motion further down is played.
  await expect(page.getByTestId('joints-close')).toHaveText('Close without making a rig')
  await page.getByTestId('joints-close').click()
  const waiting = page.getByTestId('joints-waiting')
  await expect(waiting).toContainText('You moved 2 joints. This character moves the same as before until you make a rig with them.')
  await page.getByTestId('motion-walk').click()
  await expect(page.getByTestId('character-play')).toHaveText('Pause')
  await expect(waiting).toBeInViewport({ ratio: 1 })
  await page.getByTestId('rig-repair').scrollIntoViewIfNeeded()
  await expect(waiting).toBeInViewport({ ratio: 1 })
  await page.screenshot({ path: testInfo.outputPath('waiting.png') })
  await page.reload()
  await expect(waiting).toBeVisible()
  await waiting.getByRole('button', { name: 'Look at them' }).click()
  await expect.poll(async () => place(page, 'leftLowerLeg')).toEqual(wanted)
  await expect(waiting).toHaveCount(0)
  await expect(page.getByTestId('joints-unrigged')).toContainText('until you make a rig with them')
  await page.getByTestId('joints-close').click()
  // Pressed at the foot of the panel, what becomes of the rig is still said where it can be seen, and the button leads on.
  await page.getByTestId('joints-fix').click()
  const panel = page.locator('.animate-panel')
  const toFoot = () => panel.evaluate(element => element.scrollTo({ top: element.scrollHeight }))
  await toFoot()
  await page.getByTestId('joints-rig').click()
  await toFoot()
  await expect(page.getByTestId('rig-progress')).toContainText('Making a new rig')
  await expect(page.getByTestId('rig-progress')).toBeInViewport({ ratio: 1 })
  await expect(page.getByTestId('rig-made')).toContainText('Version 3 is ready', { timeout: 45_000 })
  await expect(page.getByTestId('rig-made')).toBeInViewport({ ratio: 1 })
  await expect(page.getByTestId('rig-progress')).toHaveCount(0)
  await expect(page.getByTestId('joints-open')).toHaveText('Open version 3')
  await page.screenshot({ path: testInfo.outputPath('ready.png') })
  // Left and come back to, it is still waiting to be looked at, also where it was never written down which joints it was made from.
  await page.reload()
  await expect(page.getByTestId('rig-made')).toContainText('Version 3 is ready')
  await expect(waiting).toHaveCount(0)
  await page.evaluate(() => { for (const key of Object.keys(localStorage)) if (key.includes('joints.asked')) localStorage.removeItem(key) })
  await page.reload()
  await expect(page.getByTestId('rig-made')).toBeVisible()
  await expect(waiting).toHaveCount(0)

  // Another try starts from the same joints, one of them moved again.
  await page.getByTestId('joints-fix').click()
  await page.getByTestId('grip-leftLowerLeg').focus()
  await page.keyboard.press('ArrowUp')
  await expect(page.getByTestId('joints-open')).toHaveCount(0)
  const second = await place(page, 'leftLowerLeg')
  await page.getByTestId('joints-close').click()
  await waiting.getByTestId('joints-waiting-rig').click()
  await expect(waiting).toHaveCount(0)

  // The rig finishes while something else is being done, and takes none of it away.
  await page.getByTestId('note-write').click()
  await page.getByTestId('note-body').fill('Half a thought')
  await expect(page.getByTestId('rig-made')).toContainText('Version 4 is ready', { timeout: 45_000 })
  await expect(page.getByTestId('note-body')).toHaveValue('Half a thought')
  await expect(page.getByTestId('animate-version').locator('option')).toHaveCount(4)

  // The new version waits for a verdict; the old one is still there, unchanged.
  await page.getByRole('button', { name: 'Open version 4' }).click()
  await expect(page.getByTestId('rig-decision')).toBeVisible()
  const next = page.url().split('/').at(-1)!
  expect(next).not.toBe(made)
  const versions = await (await page.request.get(`/api/assets/${next}/revisions`)).json() as { id: string; revisionPrompt?: string }[]
  expect(versions.map(version => version.id)).toEqual(expect.arrayContaining([made, next]))
  expect(JSON.stringify(versions)).toContain('joints placed by hand: left knee')
  await page.getByTestId('pose-squat').click()
  await page.getByRole('button', { name: 'At rest' }).click()
  await expect.poll(async () => Math.abs((await place(page, 'leftFoot'))[1] - 0.07)).toBeLessThan(0.02)

  // Refused, it is no longer offered.
  await page.getByTestId('rig-decision').getByRole('textbox').fill('The knees are too high.')
  await page.getByRole('button', { name: 'Refuse' }).click()
  await page.getByTestId('animate-version').selectOption(made)
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')
  await expect(page.getByTestId('rig-repair')).toBeVisible()
  await expect(page.getByTestId('rig-made')).toHaveCount(0)

  // The last placements are still there for another try.
  // They have their rig, so nothing is waiting, until one is moved again.
  await page.reload()
  await page.getByTestId('joints-fix').click()
  await expect.poll(async () => place(page, 'leftLowerLeg')).toEqual(second)
  await expect(page.getByTestId('joints-close')).toHaveText('Close')
  await expect(page.getByTestId('joints-unrigged')).toHaveCount(0)
  await page.getByTestId('grip-leftLowerLeg').focus()
  await page.keyboard.press('ArrowUp')
  await expect(page.getByTestId('joints-close')).toHaveText('Close without making a rig')
  await page.getByRole('button', { name: 'Undo' }).click()
  await expect(page.getByTestId('joints-close')).toHaveText('Close')
  await page.getByRole('button', { name: 'Put both back' }).click()
  await expect.poll(async () => place(page, 'leftLowerLeg')).toEqual(left)
  await expect.poll(async () => place(page, 'rightLowerLeg')).toEqual(right)
  clean()
})

test('a rig that failed leaves the moved joints waiting, and says so', async ({ page }, testInfo) => {
  test.setTimeout(60_000)
  const { made } = await rigged(page, `failed-${testInfo.project.name}`)
  await page.goto(`/animate/${made}`)
  await page.getByTestId('joints-fix').click()
  await page.getByTestId('grip-leftLowerLeg').focus()
  await page.keyboard.press('ArrowUp')
  const job = '22222222-3333-4444-8555-666666666666'
  let state = 'Running'
  await page.route(`**/api/characters/${made}/repair`, route => route.fulfill({ status: 202, json: { id: job, kind: 'Rig', state, phase: 'Starting', progress: 0 } }))
  await page.route(`**/api/jobs/${job}`, route => route.fulfill({ json: { id: job, kind: 'Rig', state, phase: 'Building', progress: 40, error: state === 'Failed' ? 'The rig did not pass its checks.' : undefined } }))
  await page.getByTestId('joints-rig').click()
  await expect(page.getByTestId('joints-rig')).toHaveText('Rigging…')
  await page.getByTestId('joints-close').click()
  await expect(page.getByTestId('joints-waiting')).toHaveCount(0)
  state = 'Failed'
  await expect(page.getByTestId('rig-progress').getByRole('alert')).toContainText('did not pass')
  await expect(page.getByTestId('rig-progress')).toBeInViewport({ ratio: 1 })
  await expect(page.getByTestId('joints-waiting')).toContainText('You moved 2 joints.')
  await page.reload()
  await expect(page.getByTestId('joints-waiting')).toBeVisible()
})

test('something wrong is written down where it is seen, found again there, and answered by an assistant with joints to try', async ({ page }, testInfo) => {
  test.setTimeout(90_000)
  const clean = watchErrors(page)
  const name = `kangaroo-${testInfo.project.name}`
  const { plain, made } = await rigged(page, name)
  await page.goto(`/animate/${made}`)
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')
  await page.getByTestId('motion-walk').click()
  await expect(page.getByTestId('character-play')).toHaveText('Pause')
  await page.getByRole('button', { name: 'Left', exact: true }).click()
  await page.getByTestId('character-play').click()
  await page.getByTestId('character-time').fill('0.5')
  const seen = await place(page, 'leftFoot')
  await page.getByTestId('note-write').click()
  await expect(page.getByTestId('note-writer')).toContainText('Walk')
  await page.getByTestId('note-body').fill('It bends as if it had a second knee.')
  await page.getByTestId('note-part').selectOption('leftUpperLeg')
  await page.getByTestId('note-save').click()
  const note = page.getByTestId('character-note').filter({ hasText: 'second knee' })
  await expect(note).toContainText('left hip')

  // Said while it plays, it stops there, and that is the moment kept.
  await page.getByTestId('motion-wave').click()
  await expect.poll(async () => Number(await stage(page).getAttribute('data-time'))).toBeGreaterThan(0.6)
  await page.getByTestId('note-write').click()
  await expect(page.getByTestId('character-play')).toHaveText('Play')
  const stopped = Number(await stage(page).getAttribute('data-time'))
  expect(stopped).toBeGreaterThan(0.6)
  await page.getByTestId('note-body').fill('This hand is stiff.')
  await page.getByTestId('note-save').click()
  await expect(page.getByTestId('character-note').filter({ hasText: 'stiff' })).toBeVisible()
  const kept = await (await page.request.get(`/api/characters/${made}/notes`)).json() as { body: string; context: { time: number } }[]
  expect(kept.find(entry => entry.body.includes('stiff'))!.context.time).toBeCloseTo(stopped, 2)

  // A motion left half made there is only let go of when the artist says so, and then it is.
  await page.getByTestId('motion-new').click()
  await page.getByTestId('motion-name').fill('Never saved')
  page.once('dialog', dialog => void dialog.accept())

  // Found again from another version of the character, at the same moment of the same motion.
  await page.goto(`/animate/${plain}`)
  await expect(note).toContainText('Version 2')
  await note.getByTestId('note-show').click()
  await expect(page).toHaveURL(new RegExp(`${made}$`))
  await expect(stage(page)).toHaveAttribute('data-state', 'ready')
  await expect.poll(async () => Number(await stage(page).getAttribute('data-time'))).toBeCloseTo(0.5, 2)
  await expect.poll(async () => place(page, 'leftFoot')).toEqual(seen)
  await expect(page.getByTestId('motion-editor')).toHaveCount(0)

  // The assistant's answer turns up by itself, and trying it changes only what is on screen.
  const call = await page.request.post('/mcp', {
    headers: { Accept: 'application/json, text/event-stream', 'Content-Type': 'application/json' },
    data: { jsonrpc: '2.0', id: 1, method: 'tools/call', params: { name: 'suggest_character_joints', arguments: { character: made, joints: { leftLowerLeg: [0.12, 0.56, 0.02] }, why: 'The knee sits in the shin.' } } },
  })
  expect(call.ok(), await call.text()).toBe(true)
  const idea = page.getByTestId('character-note').filter({ hasText: 'sits in the shin' })
  await expect(idea).toContainText('From the assistant', { timeout: 12_000 })
  // The artist has placed a joint of their own; the suggestion comes on top of it, and Undo gives theirs back.
  await page.getByTestId('joints-fix').click()
  await page.getByTestId('joint-both').uncheck()
  await page.getByTestId('grip-rightLowerLeg').focus()
  await page.keyboard.press('ArrowUp')
  const [before, mine] = [await place(page, 'leftLowerLeg'), await place(page, 'rightLowerLeg')]
  await page.getByTestId('joints-close').click()
  await idea.getByRole('button', { name: 'Try this joint' }).click()
  await expect.poll(async () => place(page, 'leftLowerLeg')).toEqual([0.12, 0.56, 0.02])
  expect(await place(page, 'rightLowerLeg')).toEqual(mine)
  await page.getByRole('button', { name: 'Undo' }).click()
  await expect.poll(async () => place(page, 'leftLowerLeg')).toEqual(before)
  expect(await place(page, 'rightLowerLeg')).toEqual(mine)
  await page.getByRole('button', { name: 'Redo' }).click()
  await expect(page.getByTestId('joints-rig')).toBeEnabled()
  await expect(page.getByTestId('joint-choice')).toBeInViewport()
  await page.screenshot({ path: testInfo.outputPath('suggested.png') })
  await page.getByTestId('joints-close').click()

  await note.getByTestId('note-done').click()
  await expect(note).toHaveCount(0)
  await page.getByRole('button', { name: 'Show 1 dealt with' }).click()
  await expect(note).toHaveCount(1)
  clean()
})
