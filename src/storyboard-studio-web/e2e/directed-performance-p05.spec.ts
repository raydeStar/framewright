import { expect, test, type BrowserContext, type Locator, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { refusedByNavigation } from './navigationRefusals'

/**
 * P05 · context-bound performance proposals, in the real application
 * (docs/goals/directed-performance.md, sections 5 and 7).
 *
 * HALL-010: an actor plays "Step forward" next to a door, with a second actor
 * beside it. Revision 1 holds four beats (grip 42, knock 48, release 60, rear
 * foot plant 82 at 24 fps over 120 frames) and the right hand on the handle
 * from 42 to 60.
 *
 * (a) By hand: the artist moves the knock, proposes it over frames 40–64
 *     instead of saving, is refused a change outside the range by name,
 *     stages a second proposal, applies the first, sees the second go stale
 *     and rejects it. A manual save of the same change stores the same hash.
 * (b) Assisted: a synthetic WebMCP client (a document.modelContext shim
 *     installed by this test; NOT an actual host) reads the performance
 *     context and proposes the same change; the artist applies it from the
 *     panel and it stores the same hash again. A proposal for an actor that
 *     is not selected, against a revision that is no longer on screen, while
 *     edits are unsaved, or with no actor selected is refused.
 * (c) A pending proposal survives a reload, and a page without the shim
 *     reviews and applies it with the ordinary controls.
 * (d) No browser errors, and no request leaves the loopback host.
 *
 * On the tablet every button is tapped.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type Payload = {
  schema: string; framesPerSecond: number; durationFrames: number
  spans: { endFrame: number }[]; events: { id: string; name: string; frame: number }[]
  contacts: { id: string; effector: string; propInstanceId: string; propAssetId: string | null; localTarget: number[]; startFrame: number; endFrame: number; toleranceMm: number }[]
  cast: Record<string, unknown>; locks: Record<string, boolean>; rationale: string
}
type Performance = {
  id: string | null; revision: number; sceneVersion: number; source: string; payloadHash: string | null
  payload: Payload; history: { revision: number; kind: string; origin: string; changes: string[]; payloadHash: string }[]
}
type Proposal = {
  id: string; origin: string; state: string; rangeStart: number; rangeEnd: number; rationale: string; baseRevision: number
  payloadHash: string; appliedRevision: number | null; staleReason: string | null
  diff: { changes: string[]; preservedLocks: string[]; unchangedOutsideRange: boolean }
}
type Envelope = { ok: boolean; status: string; code: string; message: string; retryable?: boolean; data?: Record<string, unknown> }

const fixture = (name: string) => fileURLToPath(new URL(`../../../fixtures/glb/${name}`, import.meta.url))
const headers = { 'X-Storyboard-Studio': '1' }
const evidence = process.env.P05_EVIDENCE_DIR
const loopback = new Set(['127.0.0.1', 'localhost', '[::1]', '::1'])

/**
 * Fails on any browser error except the 400/409 a refused request logs, which the panel reports itself, and WebKit
 * refusing the outgoing page's reads during a reload (a staged or applied proposal makes the server announce a change
 * and the library refreshes itself shortly after, so a reload can land as that refresh starts).
 */
function failOnConsoleErrors(page: Page, errors: string[]) {
  const refused = refusedByNavigation(page)
  page.on('console', message => {
    if (message.type() === 'error' && !/status of (409|400)/.test(message.text())) errors.push(`${message.text()}`)
  })
  page.on('pageerror', error => { if (!refused(error)) errors.push(error.message) })
}

/** Records every request that would leave this machine. */
function watchHosts(context: BrowserContext, external: string[]) {
  context.on('request', request => {
    const url = new URL(request.url())
    if ((url.protocol === 'http:' || url.protocol === 'https:' || url.protocol === 'ws:' || url.protocol === 'wss:') && !loopback.has(url.hostname))
      external.push(request.url())
  })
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

/**
 * The synthetic WebMCP client: a document.modelContext that keeps what the
 * page registers, so the test can call a tool as a browser agent would. It is
 * this test's shim, not an actual host, and proves nothing about one.
 */
async function installSyntheticClient(page: Page) {
  await page.addInitScript(() => {
    const tools = new Map<string, unknown>()
    Object.defineProperty(window, '__p05SyntheticTools', { value: tools })
    Object.defineProperty(document, 'modelContext', { configurable: true, value: {
      registerTool(tool: { name: string }, options: { signal: AbortSignal }) {
        tools.set(tool.name, tool)
        options.signal.addEventListener('abort', () => tools.delete(tool.name), { once: true })
      },
    } })
  })
}

async function callTool(page: Page, name: string, input: Record<string, unknown> = {}) {
  return page.evaluate(async ({ name, input }) => {
    const tools = (window as unknown as { __p05SyntheticTools: Map<string, { execute: (input: object, context: object) => Promise<unknown> }> }).__p05SyntheticTools
    return tools.get(name)!.execute(input, {})
  }, { name, input }) as Promise<Envelope>
}

/**
 * Reads the performance context once the page has published what the artist
 * just did. The panel publishes its revision and range after it renders, so an
 * agent asking in that instant is told, retryably, that no actor is selected
 * yet; this asks until the answer is the one expected, then returns it.
 */
async function readContext(page: Page, expected: { code?: string; range?: [number, number]; revision?: number } = {}) {
  let result: Envelope | undefined
  await expect.poll(async () => {
    result = await callTool(page, 'get_performance_context')
    const data = result.data as { range?: { start: number; end: number }; performance?: { revision: number } } | undefined
    return [result.code,
      expected.range && data?.range ? [data.range.start, data.range.end] : expected.range,
      expected.revision !== undefined && data?.performance ? data.performance.revision : expected.revision]
  }).toEqual([expected.code ?? 'performance_context', expected.range, expected.revision])
  return result!
}

// Put the shared server back however the journey ends.
let restore: (() => Promise<void>) | undefined
test.afterEach(async () => {
  const pending = restore
  restore = undefined
  await pending?.()
})

test('P05 · a performance proposal is staged, reviewed, applied or rejected by hand and through a synthetic WebMCP client, and survives a reload', async ({ page }, testInfo) => {
  test.setTimeout(240_000)
  const errors: string[] = []
  const external: string[] = []
  failOnConsoleErrors(page, errors)
  watchHosts(page.context(), external)
  await installSyntheticClient(page)
  const tablet = testInfo.project.name === 'tablet'
  const press = (target: Locator) => tablet ? target.tap() : target.click()
  const shoot = async (target: Page, name: string, focus?: Locator) => {
    if (focus) await focus.evaluate(node => node.scrollIntoView({ block: 'start' }))
    await target.screenshot({ path: testInfo.outputPath(`${name}.png`), fullPage: false })
    if (evidence) await target.screenshot({ path: `${evidence}/${name}-${testInfo.project.name}.png`, fullPage: false })
  }

  // A project of its own, removed afterwards.
  const label = `p05-${testInfo.project.name}`
  const projectName = `P05 proposals ${testInfo.project.name}`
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

  // HALL-010, built through the ordinary routes, with revision 1 saved as P02 saves it.
  const figure = await importModel(page, fixture('rigged-figure.glb'), `${label}-figure`)
  const clips = await importModel(page, fixture('clip-arm-raise.glb'), `${label}-clips`)
  const scene = await (await page.request.post('/api/scenes', { headers, data: { name: 'HALL-010' } })).json() as { id: string }
  const actorId = crypto.randomUUID()
  const extraId = crypto.randomUUID()
  const doorId = crypto.randomUUID()
  const clip = { clipAssetId: clips, clipName: 'Step forward', start: 0, end: 2, speed: 1, time: 0, loop: false, rootMotion: 'Hold', motionVersion: 2 }
  const built = await page.request.put(`/api/scenes/${scene.id}`, { headers, data: {
    expectedVersion: 1, name: 'HALL-010', camera: { yaw: 0.6, pitch: 0.2, distance: 6, target: [0.3, 1, 0.4], fieldOfView: 40 },
    environment: { keyIntensity: 2.2, keyYaw: 0.8, keyPitch: 0.9, ambientIntensity: 1.4 },
    instances: [
      { id: actorId, assetId: figure, name: 'Hall actor', position: [0, 0, 0], rotation: [0, 0, 0], scale: [1, 1, 1], clip },
      { id: extraId, assetId: figure, name: 'Hall extra', position: [-1.2, 0, 0.4], rotation: [0, 0, 0], scale: [1, 1, 1], clip },
      { id: doorId, assetId: null, name: 'Door', position: [0.6, 0, 0.8], rotation: [0, 0, 0], scale: [1, 1, 1], placeholder: { shape: 'Box', size: [0.9, 2.0, 0.05] } },
    ],
  } })
  expect(built.ok(), await built.text()).toBe(true)
  const performanceUrl = (instanceId = actorId) => `/api/scenes/${scene.id}/instances/${instanceId}/performance`
  const stored = async (instanceId = actorId) => (await (await page.request.get(performanceUrl(instanceId))).json()) as Performance
  const proposalsOf = async (instanceId = actorId) => (await (await page.request.get(`${performanceUrl(instanceId)}/proposals`)).json()) as Proposal[]
  const projection = await stored()
  const firstSave = await page.request.put(performanceUrl(), { headers, data: {
    expectedSceneVersion: projection.sceneVersion, expectedRevision: 0, idempotencyKey: `${label}-first`,
    payload: {
      ...projection.payload, durationFrames: 120, spans: [{ ...projection.payload.spans[0], endFrame: 120 }],
      events: [{ id: 'grip', name: 'Grip', frame: 42 }, { id: 'knock', name: 'Knock', frame: 48 }, { id: 'release', name: 'Release', frame: 60 }, { id: 'plant', name: 'Rear foot plant', frame: 82 }],
      contacts: [{ id: 'handle', effector: 'RightHand', propInstanceId: doorId, propAssetId: null, localTarget: [-0.35, 1, 0.03], startFrame: 42, endFrame: 60, toleranceMm: 10 }],
      locks: { ...projection.payload.locks, casting: true },
      rationale: 'The hand closes on the handle, the knock lands, the hand lets go, one step back.',
    },
  } })
  expect(firstSave.ok(), await firstSave.text()).toBe(true)
  const first = await stored()
  expect(first.revision).toBe(1)

  const panel = (target: Page = page) => target.getByTestId('scene-performance')
  const status = (target: Page = page) => panel(target).getByTestId('performance-status')
  const beatFrame = (name: string, target: Page = page) => panel(target).getByTestId('performance-sheet').getByLabel(`${name} frame`, { exact: true })
  const card = (id: string, target: Page = page) => panel(target).getByTestId(`performance-proposal-${id}`)
  const setRange = async (start: number, end: number, target: Page = page) => {
    await panel(target).getByLabel('Proposal range from frame').fill(String(start))
    await panel(target).getByLabel('Proposal range to frame').fill(String(end))
  }
  const select = async (name: RegExp, target: Page = page) => {
    await (tablet ? target.getByTestId('scene-objects').getByRole('button', { name }).tap() : target.getByTestId('scene-objects').getByRole('button', { name }).click())
  }
  const openActor = async (target: Page = page) => {
    await target.goto('/')
    await target.getByRole('button', { name: 'Scene', exact: true }).click()
    const picker = target.getByLabel('Open scene')
    if (await picker.isVisible()) await picker.selectOption(scene.id)
    await select(/^Hall actor/, target)
    await expect(panel(target)).toBeVisible()
    await expect(status(target)).toHaveText(/^Revision \d+ · saved$/)
  }

  // ---- (a) By hand. ----
  await openActor()
  await expect(status()).toHaveText('Revision 1 · saved')
  await expect(panel().getByTestId('performance-proposals-empty')).toBeVisible()

  // The knock moves two frames; the artist proposes it over 40–64 instead of saving.
  await beatFrame('Knock').fill('50')
  await expect(status()).toHaveText('Revision 1 · unsaved changes')
  await press(panel().getByTestId('performance-fit-range'))
  await expect(panel().getByLabel('Proposal range from frame')).toHaveValue('48')
  await expect(panel().getByLabel('Proposal range to frame')).toHaveValue('50')
  await setRange(40, 64)
  await panel().getByLabel('Proposal note').fill('Let the knock land two frames later.')
  await press(panel().getByTestId('performance-propose'))
  // Staging wrote nothing: the panel is back on revision 1 as saved.
  await expect(status()).toHaveText('Revision 1 · saved')
  await expect(beatFrame('Knock')).toHaveValue('48')
  let listed = await proposalsOf()
  expect(listed).toHaveLength(1)
  const manual = listed[0]
  expect([manual.origin, manual.state, manual.rangeStart, manual.rangeEnd, manual.baseRevision]).toEqual(['manual', 'Pending', 40, 64, 1])
  expect(manual.diff.changes).toEqual(['Knock: frame 48 → 50.'])
  expect(manual.diff.preservedLocks).toEqual(['casting'])
  expect((await stored()).revision).toBe(1)
  await expect(card(manual.id)).toContainText('Knock: frame 48 → 50 · frames 40–64')
  await expect(card(manual.id)).toContainText('You, in this panel')
  await expect(card(manual.id)).toContainText('Let the knock land two frames later.')
  await expect(card(manual.id)).toContainText('Knock · frame 48')
  await expect(card(manual.id)).toContainText('Knock · frame 50')
  await expect(card(manual.id).getByTestId('performance-proposal-locks')).toHaveText('Keeps every locked value: casting.')
  await expect(card(manual.id)).toContainText('Nothing outside frames 40–64 changes.')
  await shoot(page, 'p05-manual-staged', card(manual.id))

  // A change outside the range is refused by name, and nothing is staged.
  await beatFrame('Rear foot plant').fill('90')
  await press(panel().getByTestId('performance-propose'))
  await expect(panel().getByTestId('performance-error')).toContainText('Rear foot plant (frame 82 → 90)')
  expect(await proposalsOf()).toHaveLength(1)
  await press(panel().getByRole('button', { name: 'Discard changes' }))

  // A second proposal over the same range, then the first is applied.
  await beatFrame('Release').fill('62')
  await press(panel().getByTestId('performance-propose'))
  await expect(status()).toHaveText('Revision 1 · saved')
  listed = await proposalsOf()
  const release = listed.find(item => item.id !== manual.id)!
  expect(release.diff.changes).toEqual(['Release: frame 60 → 62.'])
  // Unsaved edits of the artist's own hold an apply back.
  await beatFrame('Grip').fill('41')
  await expect(card(manual.id).getByTestId('performance-proposal-apply')).toBeDisabled()
  await press(panel().getByRole('button', { name: 'Discard changes' }))
  await expect(card(manual.id).getByTestId('performance-proposal-apply')).toBeEnabled()
  await card(manual.id).getByTestId('performance-proposal-apply').focus()
  await page.keyboard.press('Enter')
  await expect(status()).toHaveText('Revision 2 · saved')
  await expect(beatFrame('Knock')).toHaveValue('50')
  const applied = await stored()
  expect(applied.revision).toBe(2)
  expect([applied.history[0].origin, applied.history[0].changes]).toEqual(['Proposal (manual)', ['Knock: frame 48 → 50.']])
  const appliedHash = applied.payloadHash!
  // The other was made on revision 1, so it is stale now and cannot be applied; rejecting it writes nothing.
  await expect(card(release.id)).toHaveAttribute('data-state', 'Stale')
  await expect(card(release.id)).toContainText('now revision 2; this was proposed on revision 1')
  await expect(card(release.id).getByTestId('performance-proposal-apply')).toBeDisabled()
  await shoot(page, 'p05-applied-and-stale', panel().getByTestId('performance-proposals'))
  await press(card(release.id).getByTestId('performance-proposal-reject'))
  await expect(panel().getByTestId('performance-proposals-empty')).toBeVisible()
  expect((await proposalsOf()).map(item => [item.id, item.state, item.appliedRevision]).sort()).toEqual([[manual.id, 'Applied', 2], [release.id, 'Rejected', null]].sort())
  expect((await stored()).revision).toBe(2)

  // The same change saved by hand stores the very same content.
  await press(panel().getByTestId('performance-undo'))
  await expect(status()).toHaveText('Revision 3 · saved')
  await beatFrame('Knock').fill('50')
  await press(panel().getByTestId('performance-save'))
  await expect(status()).toHaveText('Revision 4 · saved')
  expect((await stored()).payloadHash).toBe(appliedHash)
  await press(panel().getByTestId('performance-undo'))
  await expect(status()).toHaveText('Revision 5 · saved')
  expect((await stored()).payloadHash).toBe(first.payloadHash)

  // ---- (b) Through the synthetic WebMCP client. ----
  await expect.poll(() => page.evaluate(() => (window as unknown as { __p05SyntheticTools: Map<string, unknown> }).__p05SyntheticTools.size)).toBe(14)
  await setRange(40, 64)
  const context = await readContext(page, { range: [40, 64], revision: 5 })
  expect(context.ok, context.message).toBe(true)
  const data = context.data as { stateToken: string; scene: { version: number }; actor: { instanceId: string }; performance: { revision: number; lockedNames: string[] }; range: { start: number; end: number } }
  expect([data.actor.instanceId, data.performance.revision, data.range.start, data.range.end, data.stateToken]).toEqual([actorId, 5, 40, 64, first.payloadHash])
  expect(data.performance.lockedNames).toEqual(['casting'])
  const proposeInput = (over: Record<string, unknown> = {}) => ({
    instanceId: actorId, expectedSceneVersion: data.scene.version, expectedRevision: data.performance.revision, observedStateToken: data.stateToken,
    rationale: 'Let the knock land two frames later.', idempotencyKey: crypto.randomUUID(), beats: [{ id: 'knock', frame: 50 }], ...over,
  })
  const proposed = await callTool(page, 'propose_performance_change', proposeInput())
  expect(proposed.ok, proposed.message).toBe(true)
  expect(proposed.code).toBe('performance_proposal_staged')
  const assisted = proposed.data as unknown as Proposal
  expect([assisted.origin, assisted.state, assisted.rangeStart, assisted.rangeEnd]).toEqual(['webmcp', 'Pending', 40, 64])
  // It writes no revision, and it shows up in the panel without a reload.
  expect((await stored()).revision).toBe(5)
  await expect(card(assisted.id)).toContainText('Browser agent · WebMCP')
  await expect(card(assisted.id)).toContainText('Knock: frame 48 → 50 · frames 40–64')
  await shoot(page, 'p05-agent-proposal', card(assisted.id))
  await press(card(assisted.id).getByTestId('performance-proposal-apply'))
  await expect(status()).toHaveText('Revision 6 · saved')
  const agentApplied = await stored()
  expect(agentApplied.history[0].origin).toBe('Proposal (webmcp)')
  // The assisted path and the manual path saved the same state.
  expect(agentApplied.payloadHash).toBe(appliedHash)

  // Refused: no actor selected.
  await select(/^Door/)
  await expect(panel()).toHaveCount(0)
  await readContext(page, { code: 'no_actor_selected' })
  // Refused: another actor than the one selected. The agent read the extra's context while it was selected...
  await select(/^Hall extra/)
  await expect(status()).toHaveText('No performance yet · the clip plays as one span')
  const extraContext = await readContext(page, { revision: 0 })
  expect(extraContext.ok, extraContext.message).toBe(true)
  const extra = extraContext.data as { stateToken: string; scene: { version: number }; performance: { revision: number } }
  // ...but the artist has moved back to the Hall actor.
  await select(/^Hall actor/)
  await expect(status()).toHaveText('Revision 6 · saved')
  const beforeEdits = (await readContext(page, { revision: 6 })).data as { stateToken: string; performance: { revision: number } }
  const wrong = await callTool(page, 'propose_performance_change', proposeInput({
    instanceId: extraId, expectedSceneVersion: extra.scene.version, expectedRevision: extra.performance.revision, observedStateToken: extra.stateToken,
    beats: [{ id: 'look', name: 'Look', frame: 24 }],
  }))
  expect([wrong.ok, wrong.code]).toEqual([false, 'wrong_target'])
  expect(await proposalsOf(extraId)).toEqual([])
  // Refused: unsaved edits in the panel, even with a context the agent read just before them.
  await beatFrame('Release').fill('61')
  await readContext(page, { code: 'unsaved_performance' })
  const overDraft = await callTool(page, 'propose_performance_change', proposeInput({
    expectedRevision: beforeEdits.performance.revision, observedStateToken: beforeEdits.stateToken, beats: [{ id: 'grip', frame: 44 }],
  }))
  expect([overDraft.ok, overDraft.code]).toEqual([false, 'unsaved_performance'])
  // Refused: a revision no longer on screen. The agent read revision 6; the artist saves revision 7.
  await press(panel().getByRole('button', { name: 'Discard changes' }))
  const sixth = (await readContext(page, { revision: 6 })).data as { stateToken: string; performance: { revision: number } }
  await beatFrame('Release').fill('61')
  await press(panel().getByTestId('performance-save'))
  await expect(status()).toHaveText('Revision 7 · saved')
  await readContext(page, { revision: 7 })
  const stale = await callTool(page, 'propose_performance_change', proposeInput({
    expectedRevision: sixth.performance.revision, observedStateToken: sixth.stateToken, beats: [{ id: 'plant', frame: 84 }],
  }))
  expect([stale.ok, stale.code, stale.retryable]).toEqual([false, 'stale_context', true])
  // None of the refusals staged anything.
  expect((await proposalsOf()).filter(item => item.state === 'Pending')).toEqual([])

  // ---- (c) Reconnect. ----
  // A fresh read and a proposal for the plant, over the range the artist chose for it.
  await setRange(76, 90)
  const seventh = (await readContext(page, { range: [76, 90], revision: 7 })).data as { stateToken: string; scene: { version: number }; performance: { revision: number } }
  const plant = await callTool(page, 'propose_performance_change', proposeInput({
    expectedRevision: seventh.performance.revision, observedStateToken: seventh.stateToken, rationale: 'Plant a touch later.', beats: [{ id: 'plant', frame: 84 }],
  }))
  expect(plant.ok, plant.message).toBe(true)
  const pending = plant.data as unknown as Proposal
  expect([pending.rangeStart, pending.rangeEnd]).toEqual([76, 90])
  await page.reload()
  await openActor()
  await expect(card(pending.id)).toHaveAttribute('data-state', 'Pending')
  await expect(card(pending.id)).toContainText('Rear foot plant: frame 82 → 84 · frames 76–90')

  // A page with no WebMCP at all reviews and applies it with the ordinary controls.
  const plain = await page.context().newPage()
  failOnConsoleErrors(plain, errors)
  await openActor(plain)
  expect(await plain.evaluate(() => 'modelContext' in document)).toBe(false)
  await expect(card(pending.id, plain)).toContainText('Plant a touch later.')
  await shoot(plain, 'p05-reconnected-without-webmcp', card(pending.id, plain))
  await press(card(pending.id, plain).getByTestId('performance-proposal-apply'))
  await expect(status(plain)).toHaveText('Revision 8 · saved')
  await expect(beatFrame('Rear foot plant', plain)).toHaveValue('84')
  const last = await stored()
  expect([last.revision, last.history[0].origin, last.history[0].changes]).toEqual([8, 'Proposal (webmcp)', ['Rear foot plant: frame 82 → 84.']])
  // Applying approved, rendered and dispatched nothing.
  const studio = await (await page.request.get('/api/studio')).json() as { jobs: unknown[] }
  expect(studio.jobs).toEqual([])
  await plain.close()

  // ---- (d) ----
  expect(errors, `Browser errors: ${errors.join('\n')}`).toEqual([])
  expect(external, `Requests that left the loopback host: ${external.join('\n')}`).toEqual([])
})
