import { expect, test, type Locator, type Page } from '@playwright/test'
import { createHash } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

/**
 * P04 · a motion candidate for a held contact, by hand, in the real application
 * (docs/goals/directed-performance.md, P04).
 *
 * HALL-010: the actor's saved performance holds the left hand on the door from
 * frame 42 to 60. From the Motion inspector, without any assistant, the artist
 * reads which library actions are available (pivot is not), plans an idle that
 * hands over to a reach, is told which pair of actions breaks the plan, fixes
 * it, and makes a candidate. The compiler offers animation-sequence, so the
 * whole plan is assembled into one clip from frame 0 and its hand-over is
 * measured; the contact is held on that clip. The stand-in compiler answers
 * with P03's numbers (the library clip slips 311 mm, the candidate holds) and
 * fixed plausible hand-over numbers. The artist rejects it with a note,
 * corrects the anchor by 2 cm, approves attempt 2, and uses it in the
 * performance: the assembled clip plays from frame 0, so grip, knock and
 * release stay on frames 42, 48 and 60. After a reload the approved clip's
 * bytes are unchanged, and changing the decision is refused. On the tablet
 * every button is tapped.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type Performance = {
  id: string | null; revision: number; source: string
  payload: Record<string, unknown> & { spans: Record<string, unknown>[] }
}
type Attempt = {
  id: string; number: number; state: string; decision: string; clipAssetId: string | null; clipContentHash: string | null
  correctionOf: string | null; usedInRevision: number | null; inputs: { adjustCm: number[]; anchorCm: number[]; clip: string; clipStartFrame: number }
  assembled: boolean; clipName: string | null
  events: { id: string; frame: number; outputFrame: number | null; covered: boolean }[]
  sequence: { clip: string; totalFrames: number; transitions: { label: string; startFrame: number; endFrame: number; passed: boolean }[] } | null
}
const assembledClip = 'Directed performance'

const fixture = (name: string) => fileURLToPath(new URL(`../../../fixtures/glb/${name}`, import.meta.url))
const headers = { 'X-Storyboard-Studio': '1' }
const evidence = process.env.P04_EVIDENCE_DIR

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

let restore: (() => Promise<void>) | undefined
test.afterEach(async () => {
  const pending = restore
  restore = undefined
  await pending?.()
})

test('P04 · a motion candidate is planned, made, rejected, corrected, approved and used, by hand', async ({ page }, testInfo) => {
  test.setTimeout(240_000)
  const verifyConsole = failOnConsoleErrors(page)
  const tablet = testInfo.project.name === 'tablet'
  const press = (target: Locator) => tablet ? target.tap() : target.click()
  const label = `p04-${testInfo.project.name}`
  const projectName = `P04 motion candidate ${testInfo.project.name}`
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

  // HALL-010 as P02 leaves it: an actor playing Arm raise, a door, and a saved
  // performance whose left hand holds the door from frame 42 to 60.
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

  const foreign: string[] = []
  page.on('request', request => {
    const url = new URL(request.url())
    if (url.protocol.startsWith('http') && !['127.0.0.1', 'localhost', '[::1]'].includes(url.hostname)) foreign.push(request.url())
  })

  const panel = page.getByTestId('motion-candidates')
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
    // The panel opens on demand: describing the compiler starts a compiler process.
    await expect(panel.getByTestId('motion-compiler-status')).toHaveCount(0)
    await press(panel.getByTestId('motion-candidates-summary'))
    await expect(panel.getByTestId('motion-compiler-status')).toBeVisible()
  }
  const attempts = async () => (await (await page.request.get(`/api/scenes/${scene.id}/instances/${actorId}/motion-candidates`)).json()) as Attempt[]

  await openActor()
  // The library says what each action covers, and which it cannot do.
  await expect(panel.getByTestId('motion-compiler-status')).toContainText('The compiler can make a candidate')
  await expect(panel.getByTestId('motion-compiler-status')).toContainText('assembling the whole plan into one clip')
  await expect(panel.getByTestId('motion-compiler-status')).toHaveAttribute('data-assembles', 'true')
  await expect(panel.getByTestId('motion-action-pivot')).toHaveAttribute('data-available', 'false')
  await expect(panel.getByTestId('motion-action-pivot')).toContainText('Unavailable:')
  await expect(panel.getByTestId('motion-action-reach')).toHaveAttribute('data-available', 'true')
  await expect(panel.getByTestId('motion-action-approach')).toContainText('80 cm/s (declared)')
  await expect(panel.getByTestId('motion-assembly-note')).toContainText('assembles the whole plan into one clip that plays from frame 0')
  // The first plan it offers starts at frame 0: an idle, then the reach around the hold.
  await expect(panel.getByTestId('motion-span-action-0')).toHaveValue('idle')
  await expect(panel.getByTestId('motion-span-start-0')).toHaveValue('0')
  await expect(panel.getByTestId('motion-span-action-1')).toHaveValue('reach')
  await expect(panel.getByTestId('motion-contact')).toHaveValue('handle')
  await shoot('p04-01-library')

  // Two actions, the second starting two frames after the first ends: refused, by the pair.
  await panel.getByTestId('motion-span-action-0').selectOption('idle')
  await panel.getByTestId('motion-span-start-0').fill('0')
  await panel.getByTestId('motion-span-end-0').fill('30')
  await panel.getByTestId('motion-span-action-1').selectOption('reach')
  await panel.getByTestId('motion-span-start-1').fill('32')
  await panel.getByTestId('motion-span-end-1').fill('75')
  await press(panel.getByTestId('motion-check'))
  const verdict = panel.getByTestId('motion-verdict')
  await expect(verdict).toHaveAttribute('data-ok', 'false')
  await expect(verdict.getByTestId('motion-transition-1')).toHaveAttribute('data-ok', 'false')
  await expect(panel.getByTestId('motion-plan-problems')).toContainText('Spans 1 and 2 (Idle → Reach)')
  await expect(panel.getByTestId('motion-plan-problems')).toContainText('no motion between')
  await expect(panel.getByTestId('motion-make')).toBeDisabled()
  await shoot('p04-02-refused-transition')

  // Overlapping by three frames on both feet hands over.
  await panel.getByTestId('motion-span-start-1').fill('27')
  // An edited plan is not the checked plan.
  await expect(panel.getByTestId('motion-verdict')).toHaveCount(0)
  await press(panel.getByTestId('motion-check'))
  await expect(verdict).toHaveAttribute('data-ok', 'true')
  await expect(verdict.getByTestId('motion-transition-1')).toHaveAttribute('data-ok', 'true')
  await expect(verdict.getByTestId('motion-transition-1')).toContainText('over 3 frames')
  await expect(verdict.getByTestId('motion-transition-1')).toContainText('declared, not measured')
  await expect(verdict).toContainText('Rear foot plant at frame 82 is outside the plan')
  await expect(verdict).toContainText("After frame 75 the actor holds the plan's last pose.")
  await shoot('p04-03-valid-plan')

  // Make the candidate. The compiler's baseline slips; its candidate holds.
  await press(panel.getByTestId('motion-make'))
  const first = panel.getByTestId('motion-attempt-1')
  await expect(first).toHaveAttribute('data-state', 'Completed', { timeout: 60_000 })
  await expect(first.getByTestId('motion-baseline')).toHaveAttribute('data-passed', 'false')
  await expect(first.getByTestId('motion-baseline')).toContainText('311.476 mm')
  await expect(first.getByTestId('motion-candidate')).toHaveAttribute('data-passed', 'true')
  await expect(first.getByTestId('motion-candidate')).toContainText('0.039 mm')
  await expect(first.getByTestId('motion-checks')).toContainText('Only the left hand chain changed.')
  await expect(first.getByTestId('motion-checks')).toContainText('Grip: frame 42 → frame 42')
  await expect(first.getByTestId('motion-checks')).toContainText('Knock: frame 48 → frame 48')
  await expect(first.getByTestId('motion-checks')).toContainText('Release: frame 60 → frame 60')
  await expect(first.getByTestId('motion-checks')).toContainText('Rear foot plant: frame 82 · Outside the plan')
  await expect(first.getByTestId('motion-attempt-inputs')).toContainText(`${assembledClip} from frame 0 · the whole plan in one clip`)
  // Beside the contact numbers: the hand-over, as the compiler measured it.
  const handOver = first.getByTestId('motion-sequence').getByTestId('motion-handover-1')
  await expect(first.getByTestId('motion-sequence')).toHaveAttribute('data-total-frames', '76')
  await expect(first.getByTestId('motion-sequence')).toContainText('as the compiler measured it, not reviewed')
  await expect(handOver).toHaveAttribute('data-passed', 'true')
  await expect(handOver).toContainText('Idle → Reach · frames 27–30')
  await expect(handOver).toContainText('6.47 cm → 9.96 cm')
  await expect(handOver).toContainText('61.5 cm/s · LeftHand, frame 28 · the clips reach 37.5, limit 150')
  await expect(handOver).toContainText('2 planted, slide ≤ 0.0002 cm')
  await expect(handOver).toContainText('Within tolerance')
  // It fits the inspector: the hand-over is no wider than its attempt, on the desktop and the tablet.
  const widths = await first.evaluate(node => ({ attempt: node.clientWidth, content: node.scrollWidth }))
  expect(widths.content, `attempt content ${widths.content}px in a ${widths.attempt}px attempt`).toBeLessThanOrEqual(widths.attempt)
  const made = (await attempts()).find(item => item.number === 1)!
  expect([made.assembled, made.clipName, made.inputs.clip, made.inputs.clipStartFrame]).toEqual([true, assembledClip, assembledClip, 0])
  expect(made.events.filter(event => event.covered).map(event => [event.frame, event.outputFrame])).toEqual([[42, 42], [48, 48], [60, 60]])
  expect(made.sequence).toMatchObject({ clip: assembledClip, totalFrames: 76, transitions: [{ label: 'Idle → Reach', startFrame: 27, endFrame: 30, passed: true }] })
  expect(made.inputs.anchorCm).toEqual([30, 30, 100])
  await shoot('p04-04-candidate-1', first)

  // Rejecting needs a reason, and keeps it.
  await expect(first.getByTestId('motion-reject')).toBeDisabled()
  await first.getByTestId('motion-note').fill('The palm sits 2 cm below the handle.')
  await press(first.getByTestId('motion-reject'))
  await expect(first).toHaveAttribute('data-decision', 'Rejected')
  await expect(first.getByTestId('motion-decision')).toHaveText('Rejected. Note: The palm sits 2 cm below the handle. The decision is final.')
  await expect(first.getByTestId('motion-approve')).toHaveCount(0)

  // One local correction: the anchor 2 cm higher in the actor's space.
  await first.getByTestId('motion-adjust-z').fill('2')
  await expect(first.getByTestId('motion-tolerance')).toBeDisabled()
  await press(first.getByTestId('motion-correct'))
  const second = panel.getByTestId('motion-attempt-2')
  await expect(second).toHaveAttribute('data-state', 'Completed', { timeout: 60_000 })
  await expect(second).toContainText('a correction')
  await expect(first.getByTestId('motion-correct')).toHaveCount(0)
  const corrected = (await attempts()).find(item => item.number === 2)!
  expect(corrected.correctionOf).toBe(made.id)
  expect(corrected.inputs.adjustCm).toEqual([0, 0, 2])
  expect(corrected.clipContentHash).not.toBe(made.clipContentHash)
  // A correction is compiled the way its attempt was: the whole plan again.
  expect([corrected.assembled, corrected.inputs.clipStartFrame]).toEqual([true, 0])
  await expect(second.getByTestId('motion-sequence')).toBeVisible()

  // Approve from the keyboard on the desktop, by touch on the tablet.
  await second.getByTestId('motion-note').fill('The palm holds the handle.')
  if (tablet) await second.getByTestId('motion-approve').tap()
  else {
    await second.getByTestId('motion-note').press('Tab')
    await expect(second.getByTestId('motion-approve')).toBeFocused()
    await page.keyboard.press('Enter')
  }
  await expect(second).toHaveAttribute('data-decision', 'Approved')
  // Approving binds nothing: the performance is still revision 1, the actor still plays the library clip.
  expect((await (await page.request.get(performanceUrl)).json() as Performance).revision).toBe(1)
  await expect(second.getByTestId('motion-use')).toBeVisible()
  await expect(second.getByTestId('motion-use-note')).toContainText('played from frame 0, where the compiler placed it: every beat plays on its own frame.')
  await shoot('p04-05-approved', second)

  // Use it: a new performance revision whose clip is the approved one.
  await press(second.getByTestId('motion-use'))
  await expect(second.getByTestId('motion-used')).toHaveText('In performance revision 2.')
  await expect(page.getByTestId('performance-status')).toHaveText('Revision 2 · saved')
  const performance = await (await page.request.get(performanceUrl)).json() as Performance
  expect(performance.revision).toBe(2)
  expect(performance.payload.spans[0]).toMatchObject({ clipAssetId: corrected.clipAssetId, clipName: assembledClip, sourceIn: 0, startFrame: 0 })
  // The beats did not move: the clip places them where the performance has them.
  expect((performance.payload as { events: { id: string; frame: number }[] }).events.map(event => [event.id, event.frame]))
    .toEqual([['grip', 42], ['knock', 48], ['release', 60], ['plant', 82]])

  // The viewer plays the approved clip on the actor.
  const stage = page.getByTestId('scene-stage')
  await expect.poll(async () => {
    const drawn = JSON.parse((await stage.evaluate(node => node.dataset.motion)) ?? '{}') as Record<string, { clip?: string }>
    return drawn[actorId]?.clip
  }, { timeout: 20_000 }).toBe(`${corrected.clipAssetId}:${assembledClip}`)
  await shoot('p04-06-used', panel)

  // Reload: the approved clip and its bytes are what was approved.
  await openActor()
  const reopened = panel.getByTestId('motion-attempt-2')
  await expect(reopened).toHaveAttribute('data-decision', 'Approved')
  await expect(reopened).toHaveAttribute('data-clip-hash', corrected.clipContentHash!)
  await expect(reopened.getByTestId('motion-used')).toHaveText('In performance revision 2.')
  await expect(reopened.getByTestId('motion-approve')).toHaveCount(0)
  const content = await page.request.get(`/api/assets/${corrected.clipAssetId}/content`)
  expect(content.ok()).toBe(true)
  expect(createHash('sha256').update(await content.body()).digest('hex')).toBe(corrected.clipContentHash)
  await expect.poll(async () => {
    const drawn = JSON.parse((await stage.evaluate(node => node.dataset.motion)) ?? '{}') as Record<string, { clip?: string }>
    return drawn[actorId]?.clip
  }, { timeout: 20_000 }).toBe(`${corrected.clipAssetId}:${assembledClip}`)

  // A decision is final.
  const change = await page.request.post(`/api/motion-candidates/${corrected.id}/decision`, { headers, data: { decision: 'Rejected', note: 'Changed my mind.' } })
  expect(change.status()).toBe(409)
  expect((await change.json()).error).toContain('was already approved')
  const after = (await attempts()).find(item => item.number === 2)!
  expect([after.decision, after.clipContentHash, after.usedInRevision]).toEqual(['Approved', corrected.clipContentHash, 2])
  await shoot('p04-07-reopened', reopened)

  expect(foreign).toEqual([])
  verifyConsole()
})
