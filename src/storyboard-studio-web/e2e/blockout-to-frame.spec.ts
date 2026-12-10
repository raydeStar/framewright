import { expect, test, type Locator, type Page } from '@playwright/test'
import { deflateSync } from 'node:zlib'

/**
 * Blockout to finished frame (docs/goals/blockout-to-frame.md): a blocked-out
 * scene still becomes the spatial plan for a finished frame. Every journey
 * here runs without a browser agent, except the one where an agent's plan
 * casts people, which uses the same WebMCP shim as the scene journeys. The
 * shim proves the contract, not a real host.
 */

test('an agent casts the people it plans, and the artist builds the same cast placed by hand', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = `${testInfo.project.name}-${Date.now().toString(36)}`
  const referenceName = `hangar-read-${label}`
  await withWebMcp(page)
  const pilot = await authority(page, `Plan pilot ${label}`, 'Character')
  const jacket = await authority(page, `Plan jacket ${label}`, 'Wardrobe')
  await picture(page, referenceName)
  await page.goto('/')
  await newScene(page)
  await page.getByTestId('scene-reference').getByLabel('Scene reference').selectOption({ label: referenceName })

  // The context offers the project's own characters and appearances to cast from.
  const context = await callTool(page, 'get_director_context', {})
  const reference = context.data!.reference as { contentHash: string }
  const offered = context.data!.castAuthorities as { id: string; category: string }[]
  expect(offered).toContainEqual(expect.objectContaining({ id: pilot.id, category: 'Character' }))
  expect(offered).toContainEqual(expect.objectContaining({ id: jacket.id, category: 'Wardrobe' }))

  // A cast the artist could not place by hand is refused, and stages nothing.
  const plansBefore = (await (await page.request.get('/api/scene-blockouts')).json() as unknown[]).length
  const person = [0.5, 1.75, 0.3]
  for (const [code, item] of [
    ['invalid_placeholder', { role: 'Faceless', shape: 'Person', size: person, identityMode: 'Exact character' }],
    ['cast_not_found', { role: 'Invented', shape: 'Person', size: person, identityMode: 'Exact character', characterReferenceId: `no-such-${label}` }],
  ] as const) {
    const refused = await callTool(page, 'propose_scene_blockout', {
      observedReferenceHash: reference.contentHash, title: `Refused ${label}`, summary: 'A cast nobody could place.',
      items: [item], idempotencyKey: `refused-${code}-${label}`,
    })
    expect(refused.ok).toBe(false)
    expect(refused.code).toBe(code)
  }
  expect(await (await page.request.get('/api/scene-blockouts')).json()).toHaveLength(plansBefore)

  const proposed = await callTool(page, 'propose_scene_blockout', {
    observedReferenceHash: reference.contentHash, title: `Hangar crew ${label}`,
    summary: 'The pilot points the way; a stranger in the same jacket waits behind.',
    items: [
      { role: 'Pilot', shape: 'Person', size: person, pose: 'Pointing', position: [0.8, 0.875, 0],
        identityMode: 'Exact character', characterReferenceId: pilot.id, wardrobeReferenceId: jacket.id },
      { role: 'Stranger', shape: 'Person', size: person, position: [-0.8, 0.875, -1], identityMode: 'Anonymous', wardrobeReferenceId: jacket.id },
    ],
    idempotencyKey: `hangar-crew-${label}`,
  })
  expect(proposed.ok, proposed.message).toBe(true)

  // The review names the cast before anything is built.
  await expect(page.getByTestId('scene-object-count')).toContainText('0 objects')
  const plan = page.getByTestId('scene-blockouts').getByTestId('scene-blockout').filter({ hasText: `Hangar crew ${label}` })
  await expect(plan).toContainText(`Person stand-in 0.50 × 1.75 × 0.30 m · pointing pose · ${pilot.name}, wearing ${jacket.name}`)
  await expect(plan).toContainText(`Person stand-in 0.50 × 1.75 × 0.30 m · neutral pose · anonymous, wearing ${jacket.name}`)
  await plan.scrollIntoViewIfNeeded()
  await page.screenshot({ path: testInfo.outputPath('blockout-plan-cast.png') })

  await plan.getByRole('button', { name: 'Build blockout scene' }).click()
  await expect(page.getByTestId('scene-object-count')).toContainText('2 objects')
  const objects = page.getByTestId('scene-objects')
  const placement = page.getByTestId('scene-placement')
  await expect(objects.getByRole('button', { name: /^Pilot/ })).toContainText(`${pilot.name}, wearing ${jacket.name}`)

  // The artist places the same pilot by hand.
  await objects.getByRole('button', { name: 'Add person stand-in' }).click()
  await placement.getByLabel('Stand-in pose').selectOption('Pointing')
  await placement.getByLabel('Stand-in identity').selectOption('Exact character')
  await placement.getByLabel('Stand-in character').selectOption(pilot.id)
  await placement.getByLabel('Stand-in appearance').selectOption(jacket.id)
  await placement.getByLabel('position X', { exact: true }).fill('2.5')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')

  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByTestId('scene-object-count')).toContainText('3 objects')
  await objects.getByRole('button', { name: /^Pilot/ }).click()
  await expect(placement.getByLabel('Stand-in identity')).toHaveValue('Exact character')
  await expect(placement.getByLabel('Stand-in character')).toHaveValue(pilot.id)
  await expect(placement.getByLabel('Stand-in appearance')).toHaveValue(jacket.id)

  // What the plan built is the cast the artist placed, byte for byte.
  const scenes = await (await page.request.get('/api/scenes')).json() as { id: string; name: string }[]
  const built = scenes.find(item => item.name === `Hangar crew ${label}`)!
  const saved = await (await page.request.get(`/api/scenes/${built.id}`)).json() as {
    instances: { name: string; planId: string | null; placeholder: { shape: string } & Record<string, unknown> }[]
  }
  const planned = saved.instances.find(instance => instance.name === 'Pilot')!
  const byHand = saved.instances.find(instance => instance.planId === null && instance.placeholder.shape === 'Person')!
  expect(planned.planId).toBeTruthy()
  expect(planned.placeholder).toEqual({
    shape: 'Person', size: person, pose: 'Pointing',
    identityMode: 'Exact character', characterReferenceId: pilot.id, wardrobeReferenceId: jacket.id,
  })
  expect(byHand.placeholder).toEqual(planned.placeholder)
  expect(saved.instances.find(instance => instance.name === 'Stranger')!.placeholder).toEqual({
    shape: 'Person', size: person, pose: 'Neutral', identityMode: 'Anonymous', wardrobeReferenceId: jacket.id,
  })

  // After the reopen the context names each stand-in's cast.
  const reread = await callTool(page, 'get_director_context', {})
  const cast = (reread.data!.objects as { name: string; cast: Record<string, unknown> | null }[]).find(item => item.name === 'Pilot')!.cast
  expect(cast).toMatchObject({ identityMode: 'Exact character', characterName: pilot.name, wardrobeName: jacket.name })
  await page.screenshot({ path: testInfo.outputPath('blockout-plan-cast-built.png') })
  verifyConsole()
})

/** The shim the scene journeys use. It proves the contract, not native host support. */
test('a person stand-in is posed joint by joint, with a handle or from the keyboard, and the pose is saved, reopened, and told', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  await page.goto('/')
  const studio = await (await page.request.get('/api/studio')).json() as { shots: { id: string }[] }
  const shot = studio.shots[0]
  // The inspection camera faces the figure, so each limb is in clear view.
  const created = await newScene(page)
  const scene = await saveScene(page, { ...created, camera: { yaw: 0, pitch: 0.1, distance: 4, target: [0, 0.9, 0], fieldOfView: 40 } }, [
    { name: 'Signaller', position: [0, 0.875, 0], rotation: [0, 0, 0], placeholder: { shape: 'Person', size: [0.5, 1.75, 0.3], pose: 'Pointing' } },
  ])
  const objects = page.getByTestId('scene-objects')
  await objects.getByRole('button', { name: /Signaller/ }).click()
  const handles = page.getByRole('group', { name: 'Object handles' })
  const stage = page.getByTestId('scene-stage')
  const joints = page.getByTestId('scene-joints')
  const words = joints.getByTestId('scene-pose-words')
  const jointField = joints.getByLabel('Pose joint')
  const turnField = (axis: string) => joints.getByLabel(`Joint turn ${axis}`, { exact: true })
  const placement = page.getByTestId('scene-placement')
  const placed = async () => Promise.all(['position X', 'position Y', 'position Z', 'rotation Y'].map(label => placement.getByLabel(label, { exact: true }).inputValue()))
  await expect(words).toContainText('Pointing preset')
  await expect(joints.getByRole('button', { name: 'Reset to Pointing' })).toBeDisabled()
  const before = await placed()

  // Pose is offered only for a person, and puts the handle on one of its joints.
  await handles.getByRole('button', { name: 'Pose' }).click()
  await expect(handles.getByRole('button', { name: 'Pose' })).toHaveAttribute('aria-pressed', 'true')
  // Keep the handle well away from the arm about to be clicked.
  await jointField.selectOption('rightKnee')
  await stage.scrollIntoViewIfNeeded()
  await expect(stage).toHaveAttribute('data-limbs', /leftShoulder/)
  const at = async (attribute: string) => JSON.parse((await stage.getAttribute(attribute))!) as unknown
  const box = (await stage.boundingBox())!
  // Clicking the upper arm chooses the shoulder that turns it.
  const limbs = await at('data-limbs') as Record<string, [number, number]>
  await page.mouse.click(box.x + limbs.leftShoulder[0], box.y + limbs.leftShoulder[1])
  await expect(jointField).toHaveValue('leftShoulder')
  await expect(handles.getByRole('button', { name: 'Pose' })).toHaveAttribute('aria-pressed', 'true')

  // Grab the joint's handle and turn it, as an artist would.
  await expect.poll(async () => {
    const [x, y] = await at('data-handle') as [number, number]
    return Math.hypot(x - limbs.leftShoulder[0], y - limbs.leftShoulder[1]) < 60
  }, { message: 'the handle sits at the left shoulder' }).toBe(true)
  const [x, y] = await at('data-handle') as [number, number]
  await page.mouse.move(box.x + x, box.y + y)
  await page.mouse.down()
  for (let step = 1; step <= 8; step += 1) await page.mouse.move(box.x + x + 50 * step / 8, box.y + y + 20 * step / 8)
  await page.mouse.up()
  await expect(words).toContainText('Custom pose from Pointing: custom pose close to pointing, with the left arm moved')
  await expect(joints.getByRole('button', { name: 'Reset to Pointing' })).toBeEnabled()
  await expect(objects.getByRole('button', { name: /Signaller/ })).toContainText('custom pose')
  // Turning a joint moves no part of the object's own placement.
  expect(await placed()).toEqual(before)

  // The same turn from the keyboard: the right elbow, bent by a typed angle.
  // The drawn forearm moves with it.
  await jointField.selectOption('rightElbow')
  const straight = (await at('data-limbs') as Record<string, number[]>).rightElbow
  await turnField('X').fill('-45')
  await turnField('X').press('Tab')
  await expect(words).toContainText('with the left arm and right arm moved')
  await expect.poll(async () => (await at('data-limbs') as Record<string, number[]>).rightElbow, { message: 'the forearm is drawn bent' }).not.toEqual(straight)
  const posedLimbs = await at('data-limbs') as Record<string, number[]>
  await page.screenshot({ path: testInfo.outputPath('posed-figure.png') })

  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText(`Version ${scene.version + 1}`)
  const saved = await (await page.request.get(`/api/scenes/${scene.id}`)).json() as Scene & { instances: { placeholder: { pose: string; joints?: Record<string, number[]> } }[] }
  // A handle grab never orbits: the saved inspection camera is the one staged.
  expect(saved.camera).toEqual(scene.camera)
  const posed = saved.instances[0].placeholder
  expect(posed.pose).toBe('Pointing')
  expect(Object.keys(posed.joints!)).toEqual(['body', 'spine', 'neck', 'leftShoulder', 'leftElbow', 'rightShoulder', 'rightElbow', 'leftHip', 'leftKnee', 'rightHip', 'rightKnee'])
  expect(posed.joints!.rightElbow).toEqual([-0.7854, 0, 0])
  expect(posed.joints!.rightShoulder).toEqual([-1.5, 0, 0])
  expect(posed.joints!.leftShoulder).not.toEqual([0, 0, 0.12])

  // Reopened, the figure holds the same pose.
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByTestId('scene-version')).toContainText(`Version ${saved.version}`)
  await objects.getByRole('button', { name: /Signaller/ }).click()
  await expect(words).toContainText('with the left arm and right arm moved')
  await jointField.selectOption('rightElbow')
  await expect(turnField('X')).toHaveValue('-45')
  // And it is drawn as it was posed, limb for limb.
  await handles.getByRole('button', { name: 'Pose' }).click()
  await expect.poll(async () => {
    const limbs = await at('data-limbs') as Record<string, number[]> | null
    return !!limbs && Object.entries(posedLimbs).every(([joint, [x, y]]) => Math.abs(limbs[joint][0] - x) <= 2 && Math.abs(limbs[joint][1] - y) <= 2)
  }, { message: 'the reopened figure is drawn in the saved pose' }).toBe(true)

  // A still of it is told as the nearest preset and the limbs that moved.
  const still = await renderStill(page, saved, shot.id)
  const told = await blocking(page, still)
  expect(told.contract).toContain("'Signaller': ")
  expect(told.contract).toContain('a custom pose close to pointing, with the left arm and right arm moved')
  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  const panel = page.getByTestId('blockout-contract')
  // A shot with one still names it; with several, the newest is chosen first.
  const choice = panel.getByLabel('Scene still for the blocking contract')
  if (await choice.count()) await expect(choice).toHaveValue(still)
  await expect(panel.locator('.blockout-objects > li').first()).toContainText('custom pose close to pointing, left arm, right arm moved')

  // Reset gives the preset back. Choosing a preset is a whole pose too, so it
  // lets go of any joint turns, and the figure saves as a bare name again.
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await objects.getByRole('button', { name: /Signaller/ }).click()
  await joints.getByRole('button', { name: 'Reset to Pointing' }).click()
  await expect(words).toContainText('Pointing preset')

  // Tilting the whole figure about its hips lifts its feet. Mid-drag the
  // figure is turned where it stands, so the ring stays under the pointer;
  // it settles back onto the floor only once the drag ends.
  await handles.getByRole('button', { name: 'Pose' }).click()
  await jointField.selectOption('body')
  await stage.scrollIntoViewIfNeeded()
  const stageBox = (await stage.boundingBox())!
  const hips = await at('data-handle') as [number, number]
  const frames = () => page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))))
  await page.mouse.move(stageBox.x + hips[0], stageBox.y + hips[1])
  await page.mouse.down()
  for (let step = 1; step <= 6; step += 1) await page.mouse.move(stageBox.x + hips[0] + 40 * step / 6, stageBox.y + hips[1] + 30 * step / 6)
  await frames()
  const midDrag = await at('data-handle') as [number, number]
  await page.mouse.up()
  expect(Math.hypot(midDrag[0] - hips[0], midDrag[1] - hips[1]), 'the ring stays under the pointer mid-drag').toBeLessThanOrEqual(2)
  await expect(words).toContainText('whole body')
  await expect.poll(async () => {
    const [x, y] = await at('data-handle') as [number, number]
    return Math.hypot(x - hips[0], y - hips[1])
  }, { message: 'the tilted figure settles onto the floor once the drag ends' }).toBeGreaterThan(10)

  await turnField('X').fill('30')
  await turnField('X').press('Tab')
  await expect(words).toContainText('Custom pose from Pointing')
  await page.getByLabel('Stand-in pose').selectOption('Kneeling')
  await expect(words).toContainText('Kneeling preset')
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText(`Version ${saved.version + 1}`)
  const reset = await (await page.request.get(`/api/scenes/${scene.id}`)).json() as { instances: { placeholder: Record<string, unknown> }[] }
  expect(reset.instances[0].placeholder.pose).toBe('Kneeling')
  expect(Object.keys(reset.instances[0].placeholder)).toEqual(['shape', 'size', 'pose'])
  verifyConsole()
})

async function withWebMcp(page: Page) {
  await page.addInitScript(() => {
    const tools = new Map<string, unknown>()
    Object.defineProperty(window, '__framewrightTools', { value: tools })
    Object.defineProperty(document, 'modelContext', { configurable: true, value: {
      registerTool(tool: { name: string }, options: { signal: AbortSignal }) {
        tools.set(tool.name, tool)
        options.signal.addEventListener('abort', () => tools.delete(tool.name), { once: true })
      },
    } })
  })
}

type Envelope = { ok: boolean; code: string; message: string; data?: Record<string, unknown> }

const callTool = (page: Page, name: string, input: object) => page.evaluate(({ name, input }) => {
  const tools = (window as unknown as { __framewrightTools: Map<string, { execute: (input: object, context: object) => Promise<unknown> }> }).__framewrightTools
  return tools.get(name)!.execute(input, {}) as Promise<unknown>
}, { name, input }) as Promise<Envelope>

const headers = { 'X-Storyboard-Studio': '1' }
type Camera = { yaw: number; pitch: number; distance: number; target: number[]; fieldOfView: number }
type Scene = { id: string; name: string; version: number; camera: Camera; environment: unknown; instances: { id: string; name: string; position: number[]; rotation: number[]; scale: number[]; placeholder: unknown }[] }
type Contract = { bindingId: string; snapshotHash: string; contract: string; objects: { name: string; facing?: string; fullBody?: boolean; centreAcross: number }[] }
type Plan = { sceneVersion: number; currentSceneVersion?: number | null; engines: { adapterId: string; name: string; canDispatch: boolean; maxReferenceImages: number; references: { name: string; willBindVisually: boolean; detail: string }[] }[] }

test('a scene still tells the shot inspector where each cast stand-in sits, and an older still keeps its words', async ({ page }, testInfo) => {
  // WebKit logs a request that a reload cancels as an access-control or load
  // failure; this journey reloads to reopen the scene, as the others do.
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = `${testInfo.project.name}-${Date.now().toString(36)}`
  await page.goto('/')
  const studio = await (await page.request.get('/api/studio')).json() as { shots: { id: string; code: string; version: number }[] }
  const shot = studio.shots[0]
  const pilot = await authority(page, `Blockout pilot ${label}`, 'Character')
  const jacket = await authority(page, `Blockout jacket ${label}`, 'Wardrobe')
  // The new authorities reach the workspace the way any reopen would.
  await page.reload()

  // Stage two cast people and a crate, placed exactly, then frame the shot
  // straight at them.
  const scene = await newScene(page)
  const person = { shape: 'Person', size: [0.5, 1.75, 0.3] }
  const staged = await saveScene(page, scene, [
    { name: 'Hero', position: [0, 0.875, 0], rotation: [0, 0, 0], placeholder: { ...person, pose: 'Pointing', identityMode: 'Exact character', characterReferenceId: pilot.id, wardrobeReferenceId: jacket.id } },
    { name: 'Passer-by', position: [1.5, 0.875, 0], rotation: [0, Math.PI / 2, 0], placeholder: { ...person, pose: 'Walking', identityMode: 'Anonymous' } },
    { name: 'Crate', position: [-1.5, 0.4, 0.5], rotation: [0, 0.4, 0], placeholder: { shape: 'Box', size: [0.8, 0.8, 0.8] } },
  ])
  // Both browsers share one journey server, so the shot may already hold
  // stills from an earlier run: a single still is named, several are a choice.
  const earlier = await shotStillCount(page, shot.id)
  const first = await renderStill(page, staged, shot.id)

  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  const panel = page.getByTestId('blockout-contract')
  const choice = panel.getByLabel('Scene still for the blocking contract')
  await expect(panel.getByRole('heading', { name: 'What the generator will be told' })).toBeVisible()
  if (earlier === 0) await expect(panel).toContainText(`From ${staged.name} · version ${staged.version}`)
  else await expect(choice).toHaveValue(first)
  const rows = panel.locator('.blockout-objects > li')
  await expect(rows).toHaveCount(3)
  await expect(rows.nth(0)).toContainText('Hero')
  await expect(rows.nth(0)).toContainText(`Person · pointing · facing front · ${pilot.name}, wearing ${jacket.name} · whole figure`)
  await expect(rows.nth(1)).toContainText('Person · walking · facing profile right · anonymous · whole figure')
  await expect(rows.nth(2)).toContainText('Block')
  // The words on screen are the service's words, exactly.
  const derived = await blocking(page, first)
  await panel.getByText('Exact words').click()
  const words = panel.getByLabel('Blocking contract text')
  await expect(words).toHaveText(derived.contract)
  expect(derived.contract).toContain(`preserve the exact identity from ${pilot.name}; use ${jacket.name} for clothing`)
  // On a tablet the inspector is a short drawer: the panel scrolls into it.
  const heading = panel.getByRole('heading', { name: 'What the generator will be told' })
  await heading.scrollIntoViewIfNeeded()
  await expect(heading).toBeInViewport()
  await page.screenshot({ path: testInfo.outputPath('blockout-contract-screen.png') })
  await rows.nth(0).scrollIntoViewIfNeeded()
  await expect(rows.nth(0)).toBeInViewport()
  await page.screenshot({ path: testInfo.outputPath('blockout-contract-objects.png') })
  await words.scrollIntoViewIfNeeded()
  await expect(words).toBeInViewport()
  await page.screenshot({ path: testInfo.outputPath('blockout-contract-words.png') })

  // Moving the hero and rendering again gives a new still. The panel follows
  // the newest, and the older still still says what it said.
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const moved = await saveScene(page, staged, staged.instances.map(item => item.name === 'Hero' ? { ...item, position: [-0.8, 0.875, 0] } : item))
  const second = await renderStill(page, moved, shot.id)
  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  await expect(choice).toHaveValue(second)
  await expect(choice.locator('option')).toHaveCount(earlier + 2)
  const newer = await blocking(page, second)
  expect(newer.objects[0].centreAcross).toBeLessThan(derived.objects[0].centreAcross)
  await panel.getByText('Exact words').click()
  await expect(words).toHaveText(newer.contract)
  await choice.selectOption(first)
  await expect(words).toHaveText(derived.contract)
  expect((await blocking(page, first)).contract).toBe(derived.contract)

  // Reading the contract made nothing: no job, manifest, or candidate.
  const jobCount = async () => ((await (await page.request.get('/api/studio')).json()) as { jobs: unknown[] }).jobs.length
  const jobs = await jobCount()
  const manifests = await (await page.request.get(`/api/shots/${shot.id}/manifests`)).json() as unknown[]
  const candidates = await (await page.request.get(`/api/shots/${shot.id}/candidates`)).json() as unknown[]
  await page.reload()
  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  await panel.getByText('Exact words').click()
  await expect(words).toHaveText(newer.contract)
  expect(await jobCount()).toBe(jobs)
  expect(await (await page.request.get(`/api/shots/${shot.id}/manifests`)).json()).toHaveLength(manifests.length)
  expect(await (await page.request.get(`/api/shots/${shot.id}/candidates`)).json()).toHaveLength(candidates.length)
  verifyConsole()
})

test('render from blockout says what each engine would receive and why it cannot start here, and an older still says so', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = `${testInfo.project.name}-${Date.now().toString(36)}`
  await page.goto('/')
  const studio = await (await page.request.get('/api/studio')).json() as { shots: { id: string }[] }
  const shot = studio.shots[0]
  const pilot = await authority(page, `Render pilot ${label}`, 'Character', await picture(page, `pilot-${label}`))
  const jacket = await authority(page, `Render jacket ${label}`, 'Wardrobe', await picture(page, `jacket-${label}`))
  const navigator = await authority(page, `Render navigator ${label}`, 'Character', await picture(page, `navigator-${label}`))
  await page.reload()

  // Two cast people with approved pictures, and a crate.
  const scene = await newScene(page)
  const person = { shape: 'Person', size: [0.5, 1.75, 0.3] }
  const staged = await saveScene(page, scene, [
    { name: 'Hero', position: [-0.6, 0.875, 0], rotation: [0, 0, 0], placeholder: { ...person, pose: 'Pointing', identityMode: 'Exact character', characterReferenceId: pilot.id, wardrobeReferenceId: jacket.id } },
    { name: 'Navigator', position: [0.9, 0.875, 0], rotation: [0, -Math.PI / 2, 0], placeholder: { ...person, pose: 'Walking', identityMode: 'Exact character', characterReferenceId: navigator.id } },
    { name: 'Crate', position: [-1.6, 0.4, 0.5], rotation: [0, 0.4, 0], placeholder: { shape: 'Box', size: [0.8, 0.8, 0.8] } },
  ])
  const still = await renderStill(page, staged, shot.id)
  const work = await countWork(page, shot.id)

  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  const panel = page.getByTestId('blockout-contract')
  const choice = panel.getByLabel('Scene still for the blocking contract')
  if (await choice.count() > 0) await expect(choice).toHaveValue(still)
  const render = panel.getByTestId('blockout-render')
  const engines = render.getByRole('radiogroup', { name: 'Render engine' }).getByRole('radio')
  await expect(engines).toHaveCount(3)
  await expect(engines.nth(0)).toContainText('ComfyUI fast draft')
  await expect(engines.nth(1)).toContainText('OpenAI GPT Image')
  await expect(engines.nth(2)).toContainText('Codex ImageGen')
  // The journey server turns ComfyUI and Codex off, so neither can start.
  await expect(engines.nth(0)).toContainText('Needs setup')
  await expect(engines.nth(2)).toContainText('Needs setup')

  // ComfyUI has two reference sockets: it says which references fill them,
  // and which travel as words and why. The screen says what the service says.
  const plan = await renderPlan(page, still)
  const comfy = plan.engines.find(item => item.adapterId === 'comfyui-fast-draft')!
  expect(comfy.maxReferenceImages).toBe(2)
  const pictures = comfy.references.filter(item => item.willBindVisually).map(item => item.name)
  expect(pictures).toContain(pilot.name)
  expect(pictures).not.toContain(jacket.name)
  await engines.nth(0).click()
  await expect(engines.nth(0)).toHaveAttribute('aria-checked', 'true')
  const load = render.getByTestId('blockout-engine-load')
  await expect(load).toHaveText(`ComfyUI fast draft receives the still and ${pictures.length} reference images (room for 2): ${pictures.join(', ')}.`)
  const words = render.getByRole('list', { name: 'References sent as words only' })
  await expect(words).toContainText(`${jacket.name}: Text canon travels; all 2 visual reference slots are already assigned.`)
  await expect(render.getByRole('note')).toContainText('ComfyUI fast draft is unavailable.')
  await expect(render.getByRole('note')).toContainText('turned off')
  await expect(render.getByRole('button', { name: 'Render from blockout with ComfyUI fast draft' })).toBeDisabled()
  await load.scrollIntoViewIfNeeded()
  await expect(load).toBeInViewport()
  await page.screenshot({ path: testInfo.outputPath('blockout-render-engines.png') })
  const expectFits = () => expectFitsWithin(render)
  await expectFits()

  // GPT Image has room for eight, so every cast picture goes as an image.
  await engines.nth(1).click()
  await expect(engines.nth(1)).toHaveAttribute('aria-checked', 'true')
  await expect(load).toContainText('(room for 8)')
  for (const name of [pilot.name, navigator.name, jacket.name]) await expect(load).toContainText(name)
  await expectFits()

  // Looking prepared nothing.
  expect(await countWork(page, shot.id)).toEqual(work)

  // Saving the scene after the still: the still says it is older, and the
  // button opens that scene even when another scene was saved more recently.
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const moved = await saveScene(page, staged, staged.instances.map(item => item.name === 'Hero' ? { ...item, position: [-1, 0.875, 0] } : item))
  await newScene(page)
  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  if (await choice.count() > 0) await choice.selectOption(still)
  const age = render.locator('.blockout-stale')
  await expect(age).toContainText(`This still is older than the scene: it shows version ${staged.version}, and the scene is now at version ${moved.version}.`)
  await age.scrollIntoViewIfNeeded()
  await expectFits()
  await page.screenshot({ path: testInfo.outputPath('blockout-render-older-still.png') })
  await age.getByRole('button', { name: 'Open the scene to render a new still' }).click()
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(moved.name)
  await expect(page.getByTestId('scene-version')).toContainText(`Version ${moved.version}`)
  expect(await countWork(page, shot.id)).toEqual(work)
  verifyConsole()
})

test('an end still is rendered to match a start draft, and a blockout pair fills in a video without saving anything', async ({ page }, testInfo) => {
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = `${testInfo.project.name}-${Date.now().toString(36)}`
  await page.goto('/')
  const studio = await (await page.request.get('/api/studio')).json() as { shots: { id: string; code: string }[] }
  const shot = studio.shots[0]
  const pilot = await authority(page, `Pair pilot ${label}`, 'Character', await picture(page, `pair-pilot-${label}`))
  await page.reload()

  // Two ends on one set: the hero on the left, then walked across to the right.
  const scene = await newScene(page)
  const person = { shape: 'Person', size: [0.5, 1.75, 0.3] }
  const opening = await saveScene(page, scene, [
    { name: 'Hero', position: [-3, 0.875, 0], rotation: [0, 0, 0], placeholder: { ...person, pose: 'Neutral', identityMode: 'Exact character', characterReferenceId: pilot.id } },
    { name: 'Crate', position: [0, 0.4, -1], rotation: [0, 0, 0], placeholder: { shape: 'Box', size: [0.8, 0.8, 0.8] } },
  ])
  const startStill = await renderStill(page, opening, shot.id)
  const startVersion = await currentCandidate(page, shot.id)
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const closing = await saveScene(page, opening, opening.instances.map(item => item.name === 'Hero'
    ? { ...item, position: [3, 0.875, 0], placeholder: { ...(item.placeholder as object), pose: 'Walking' } }
    : item))
  const endStill = await renderStill(page, closing, shot.id)
  const endVersion = await currentCandidate(page, shot.id)
  const work = await countWork(page, shot.id)

  // The journey server has no engine that can render, so it holds no
  // finished draft to match. A stand-in plan offers the start still's own
  // version as one, so the picker can be driven. BlockoutPairTests prove the
  // service's choosing, freezing, and pairing, and the stand-in engine run
  // proves them in the real app.
  const offered = { candidateId: startVersion.id, version: startVersion.version, bindingId: startStill, stillTime: 0, assetId: startVersion.assetId, assetUrl: startVersion.assetUrl }
  await page.route(`**/api/scene-stills/${endStill}/render-plan*`, async route => {
    const url = new URL(route.request().url())
    const response = await route.fetch({ url: `${url.origin}${url.pathname}` })
    const plan = await response.json() as Plan
    // GPT Image is offered as ready so the action can be pressed; the press
    // itself is caught below and never reaches an engine.
    const engines = plan.engines.map(item => item.adapterId === 'openai-gpt-image' ? { ...item, canDispatch: true } : item)
    await route.fulfill({ response, json: { ...plan, engines, startDrafts: [offered], startCandidateId: url.searchParams.get('startCandidateId') } })
  })
  const sent: unknown[] = []
  await page.route(`**/api/scene-stills/${endStill}/render-from-blockout`, async route => {
    sent.push(route.request().postDataJSON())
    // Answered as a packet that already ran, so the panel stops before any check or dispatch.
    await route.fulfill({ json: { id: crypto.randomUUID(), manifestHash: 'stand-in', state: 'Completed' } })
  })

  await page.getByRole('button', { name: 'Shot', exact: true }).click()
  const panel = page.getByTestId('blockout-contract')
  await panel.getByLabel('Scene still for the blocking contract').selectOption(endStill)
  const render = panel.getByTestId('blockout-render')
  const match = render.getByTestId('blockout-match')
  const picker = match.getByLabel('Start draft to match')
  await expect(picker).toHaveValue('')
  await expect(picker.locator('option')).toHaveText(['None: render this still on its own', `Draft v${startVersion.version} · from the still at 0.00 s`])
  await expect(match).toContainText('render this still to match it, then make a video from the pair')
  await expect(render.locator('.blockout-render-action')).toHaveText(/^Render from blockout with /)

  // Choosing the start asks the service again with it, shows the picture,
  // and says what goes first; the action becomes Render end to match.
  const askedWithStart = page.waitForRequest(request => request.url().endsWith(`/api/scene-stills/${endStill}/render-plan?startCandidateId=${startVersion.id}`))
  await picker.selectOption(startVersion.id)
  await askedWithStart
  const thumbnail = match.getByRole('img', { name: `Start draft v${startVersion.version}` })
  await expect(thumbnail).toBeVisible()
  await expect.poll(() => thumbnail.evaluate(image => (image as HTMLImageElement).naturalWidth)).toBeGreaterThan(0)
  await expect(match).toContainText(`Draft v${startVersion.version} goes first, ahead of every reference, so the end keeps its people, clothing, place, and light.`)
  await expect(render.locator('.blockout-render-action')).toHaveText(/^Render end to match with /)
  await match.scrollIntoViewIfNeeded()
  await expectFitsWithin(render)
  await page.screenshot({ path: testInfo.outputPath('blockout-end-to-match.png') })
  // The press freezes the end with the chosen start, for the chosen engine.
  await render.getByRole('radio', { name: /OpenAI GPT Image/ }).click()
  await render.getByRole('button', { name: 'Render end to match with OpenAI GPT Image' }).click()
  await expect(render.getByRole('alert')).toHaveText('This exact render already finished with OpenAI GPT Image. Its draft is in the version stack.')
  expect(sent).toEqual([{ expectedShotVersion: expect.any(Number), adapterId: 'openai-gpt-image', startCandidateId: startVersion.id }])
  // The start still cannot match its own draft, so it offers nothing; the
  // end still keeps its choice until the artist clears it.
  await panel.getByLabel('Scene still for the blocking contract').selectOption(startStill)
  await expect(render.getByTestId('blockout-match')).toHaveCount(0)
  await expect(render.locator('.blockout-render-action')).toHaveText(/^Render from blockout with /)
  await panel.getByLabel('Scene still for the blocking contract').selectOption(endStill)
  await expect(picker).toHaveValue(startVersion.id)
  await expect(render.locator('.blockout-render-action')).toHaveText(/^Render end to match with /)
  await picker.selectOption('')
  await expect(render.locator('.blockout-render-action')).toHaveText(/^Render from blockout with /)
  expect(await countWork(page, shot.id)).toEqual(work)

  // With no end rendered to match, Generate video offers no pair.
  const generate = page.getByRole('button', { name: 'Generate video from this image' })
  await generate.click()
  const dialog = page.getByRole('dialog', { name: `Generate ${shot.code} video` })
  await expect(dialog.getByRole('combobox', { name: 'Start frame' })).toBeVisible()
  await expect(dialog.getByTestId('video-blockout-pair')).toHaveCount(0)
  await dialog.getByRole('button', { name: 'Cancel' }).click()
  await expect(dialog).toHaveCount(0)

  // A stand-in pair of the two versions, as the service lists one once an
  // end has been rendered to match.
  const brief = 'One continuous take from the start frame to the end frame. Hero moves right across the frame, from the left third to the right third, and goes from neutral to walking. The camera holds still. Everything else stays where it is.'
  await page.route(`**/api/shots/${shot.id}/blockout-pairs`, route => route.fulfill({ json: [{
    startCandidateId: startVersion.id, startVersion: startVersion.version, startBindingId: startStill, startStillTime: 0,
    endCandidateId: endVersion.id, endVersion: endVersion.version, endBindingId: endStill, endStillTime: 0, motionBrief: brief,
  }] }))
  await generate.click()
  const pair = dialog.getByTestId('video-blockout-pair')
  await expect(pair).toContainText(`Blockout pair · Draft v${startVersion.version} → v${endVersion.version}`)
  const writes: string[] = []
  page.on('request', request => { if (request.method() !== 'GET') writes.push(`${request.method()} ${request.url()}`) })
  await pair.getByRole('button', { name: 'Use blockout pair' }).click()
  await expect(dialog.getByRole('combobox', { name: 'Start frame' })).toHaveValue(startVersion.id)
  await expect(dialog.getByRole('combobox', { name: 'End frame' })).toHaveValue(endVersion.id)
  await expect(dialog.getByLabel('Motion and directing brief')).toHaveValue(brief)
  // The ends still have to be checked by eye before anything is prepared.
  const confirm = dialog.locator('.endpoint-confirm input')
  await expect(confirm).not.toBeChecked()
  await expect(dialog.getByRole('button', { name: 'Review Low settings' })).toBeDisabled()
  await pair.scrollIntoViewIfNeeded()
  await page.screenshot({ path: testInfo.outputPath('blockout-pair-video.png') })
  expect(writes, 'Filling in the pair saved something').toEqual([])
  expect(await countWork(page, shot.id)).toEqual(work)

  // Preparing is the ordinary video path, frozen from the two versions.
  await confirm.check()
  const preparedResponse = page.waitForResponse(response => response.url().endsWith(`/api/shots/${shot.id}/video-manifests/prepare`))
  await dialog.getByRole('button', { name: 'Review Low settings' }).click()
  const prepared = await (await preparedResponse).json() as { compositionAssetId: string; lastFrameAssetId: string; creativeBrief: string; purpose: string }
  expect(prepared.purpose).toBe('Video')
  expect([prepared.compositionAssetId, prepared.lastFrameAssetId]).toEqual([startVersion.assetId, endVersion.assetId])
  expect(prepared.creativeBrief).toContain(brief)
  await expect(dialog.locator('.video-manifest-proof')).toContainText(`v${startVersion.version} → v${endVersion.version}`)
  expect((await countWork(page, shot.id)).manifests).toBe(work.manifests + 1)
  await dialog.getByRole('button', { name: 'Cancel' }).click()
  verifyConsole()
})

async function currentCandidate(page: Page, shotId: string) {
  const response = await page.request.get(`/api/shots/${shotId}/candidates`)
  expect(response.ok()).toBe(true)
  const current = (await response.json() as { id: string; version: number; isCurrent: boolean; assetId: string; assetUrl: string }[]).find(item => item.isCurrent)
  expect(current).toBeTruthy()
  return current!
}

/**
 * Nothing runs past the side of the inspector, no label is wider than its own
 * button, and every button is a whole touch target. A label that cannot wrap
 * stays inside the inspector while spilling over its own padding, so the edge
 * alone does not show it.
 */
async function expectFitsWithin(render: Locator) {
  const layout = await render.evaluate(element => {
    const edge = element.getBoundingClientRect().right
    const past = [...element.querySelectorAll('*')].filter(item => item.getBoundingClientRect().right > edge + 0.5)
      .map(item => `${item.tagName.toLowerCase()}.${item.className} ${Math.round(item.getBoundingClientRect().right - edge)}px`)
    const buttons = [...element.querySelectorAll('button')]
    const cramped = buttons.filter(item => item.scrollWidth > item.clientWidth)
      .map(item => `${item.textContent} by ${item.scrollWidth - item.clientWidth}px`)
    const small = buttons.filter(item => item.getBoundingClientRect().height < 44)
      .map(item => `${item.textContent} ${Math.round(item.getBoundingClientRect().height)}px`)
    return { by: element.scrollWidth - element.clientWidth, past, cramped, small }
  })
  expect(layout.by, `Past the inspector edge: ${layout.past.join(', ')}`).toBeLessThanOrEqual(0)
  expect(layout.cramped, 'Labels wider than their buttons').toEqual([])
  expect(layout.small, 'Buttons shorter than a touch target').toEqual([])
}

async function authority(page: Page, name: string, category: string, imageAssetId?: string) {
  const response = await page.request.post('/api/references', {
    headers,
    data: { name, category, description: `${name}, as approved.`, lockedConstraint: 'Keep it consistent.', accent: '#8ea6cc', imageAssetId },
  })
  expect(response.ok()).toBe(true)
  return await response.json() as { id: string; name: string }
}

async function newScene(page: Page) {
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  const createdResponse = page.waitForResponse(response => response.url().endsWith('/api/scenes') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'New scene' }).click()
  const created = await (await createdResponse).json() as Scene
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(created.name)
  return created
}

/** Places the scene's objects exactly, then reopens it the way the artist would. */
async function saveScene(page: Page, scene: Scene, instances: { name: string; position: number[]; rotation: number[]; placeholder: unknown; id?: string }[]) {
  const response = await page.request.put(`/api/scenes/${scene.id}`, {
    headers,
    data: {
      expectedVersion: scene.version, name: scene.name, camera: scene.camera, environment: scene.environment,
      instances: instances.map(item => ({ id: item.id ?? crypto.randomUUID(), assetId: null, scale: [1, 1, 1], ...item })),
    },
  })
  expect(response.ok()).toBe(true)
  const saved = await response.json() as Scene
  await page.reload()
  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByLabel('Scene name', { exact: true })).toHaveValue(saved.name)
  await expect(page.getByTestId('scene-version')).toContainText(`Version ${saved.version}`)
  await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')
  return saved
}

/** Frames the shot straight at the stage and renders a still for review; returns the new still's id. */
async function renderStill(page: Page, scene: Scene, shotId: string) {
  const shotSetup = page.getByTestId('scene-shot')
  await shotSetup.getByLabel('Scene shot').selectOption(shotId)
  const set = async (field: string, value: string) => { await shotSetup.getByLabel(field, { exact: true }).fill(value); await shotSetup.getByLabel(field, { exact: true }).press('Tab') }
  await set('Shot camera yaw', '0')
  await set('Shot camera pitch', '0.15')
  await set('Shot camera distance', '6')
  await set('Shot camera target X', '0')
  await set('Shot camera target Y', '0.9')
  await set('Shot camera target Z', '0')
  await set('Shot camera field of view', '40')
  const before = await (await page.request.get(`/api/scenes/${scene.id}/shot-stills`)).json() as { id: string }[]
  await shotSetup.getByRole('button', { name: 'Render still for review' }).click()
  await expect(page.getByTestId('review-workspace')).toBeVisible()
  const after = await (await page.request.get(`/api/scenes/${scene.id}/shot-stills`)).json() as { id: string; sceneVersion: number; camera: Camera }[]
  expect(after).toHaveLength(before.length + 1)
  expect(after[0].sceneVersion).toBe(scene.version)
  expect(after[0].camera.distance).toBeCloseTo(6, 5)
  return after[0].id
}

async function renderPlan(page: Page, bindingId: string) {
  const response = await page.request.get(`/api/scene-stills/${bindingId}/render-plan`)
  expect(response.ok()).toBe(true)
  return await response.json() as Plan
}

/** Jobs, manifests, and candidates: what a render would create. */
async function countWork(page: Page, shotId: string) {
  const jobs = ((await (await page.request.get('/api/studio')).json()) as { jobs: unknown[] }).jobs.length
  const manifests = (await (await page.request.get(`/api/shots/${shotId}/manifests`)).json() as unknown[]).length
  const candidates = (await (await page.request.get(`/api/shots/${shotId}/candidates`)).json() as unknown[]).length
  return { jobs, manifests, candidates }
}

/** An approved picture for an authority: a small flat PNG whose colour comes from its name. */
async function picture(page: Page, name: string) {
  const response = await page.request.post('/api/assets/images', {
    headers, multipart: { file: { name: `${name}.png`, mimeType: 'image/png', buffer: flatPng(24, 24, name) } },
  })
  expect(response.ok()).toBe(true)
  return (await response.json() as { id: string }).id
}

function flatPng(width: number, height: number, label: string) {
  const crcTable = Array.from({ length: 256 }, (_, n) => { let c = n; for (let k = 0; k < 8; k += 1) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c >>> 0 })
  const crc = (bytes: Buffer) => { let c = 0xffffffff; for (const byte of bytes) c = crcTable[(c ^ byte) & 0xff] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0 }
  const chunk = (type: string, data: Buffer) => {
    const body = Buffer.concat([Buffer.from(type, 'ascii'), data])
    const length = Buffer.alloc(4); length.writeUInt32BE(data.length)
    const check = Buffer.alloc(4); check.writeUInt32BE(crc(body))
    return Buffer.concat([length, body, check])
  }
  const seed = [...label].reduce((total, character) => (total * 31 + character.charCodeAt(0)) >>> 0, 7)
  const colour = [seed & 0xff, (seed >>> 8) & 0xff, (seed >>> 16) & 0xff]
  const rows = Buffer.concat(Array.from({ length: height }, () => Buffer.from([0, ...Array.from({ length: width }, () => colour).flat()])))
  const header = Buffer.alloc(13)
  header.writeUInt32BE(width, 0); header.writeUInt32BE(height, 4); header[8] = 8; header[9] = 2
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', header), chunk('IDAT', deflateSync(rows)), chunk('IEND', Buffer.alloc(0))])
}

async function shotStillCount(page: Page, shotId: string) {
  const response = await page.request.get(`/api/shots/${shotId}/scene-stills`)
  expect(response.ok()).toBe(true)
  return (await response.json() as unknown[]).length
}

async function blocking(page: Page, bindingId: string) {
  const response = await page.request.get(`/api/scene-stills/${bindingId}/blocking`)
  expect(response.ok()).toBe(true)
  return await response.json() as Contract
}

function failOnConsoleErrors(page: Page, allowed: RegExp[] = []) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
}
