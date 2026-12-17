import { expect, test, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

/**
 * P00 · 3D playback, browser half (docs/goals/directed-performance.md, section 7).
 *
 * The real scene viewport and the motion-sample API are asked about the same
 * instance at the same scene time. The viewport publishes one landmark per
 * clip-playing object: the world position of the deepest bone under the
 * clip's first track (LeftHand for every clip here), as `data-posed`. It
 * publishes no pelvis, foot, object transform or local root, so those are
 * compared on the server side only (DirectedPerformanceP00PlaybackTests) and
 * recorded as missing browser instrumentation.
 *
 * The Playback time control moves in 0.05 s steps, so the seam and the STEP
 * key are probed at 0.05 s either side rather than one 24 fps frame (0.0417 s).
 * Every measurement is attached as p00-playback.json. The assertions pin what
 * was observed; a "divergence" assertion names the value the plan expects.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type Vec = [number, number, number]
type Row = {
  instance: string; time: number; rootMotion: string; loop: boolean; clip: string
  viewport?: Vec; apiStatus: number; apiWorld?: Vec; apiObjectTravel?: Vec; apiRootOffset?: Vec; deltaMm?: Vec; withinOneMm?: boolean
}

const fixture = (name: string) => fileURLToPath(new URL(`../../../fixtures/glb/${name}`, import.meta.url))
const headers = { 'X-Storyboard-Studio': '1' }
const times = [0, 0.95, 1, 1.05, 1.95, 2, 2.05]

function failOnConsoleErrors(page: Page, allowed: RegExp[] = []) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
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
  const name = `${label}.glb`
  const response = await page.request.post('/api/assets/models', {
    headers, multipart: { file: { name, mimeType: 'model/gltf-binary', buffer: ownFixture(source, label) } },
  })
  expect(response.ok(), await response.text()).toBe(true)
  return (await response.json()).id as string
}

const round = (value: number) => Math.round(value * 10_000) / 10_000
const vec = (values: number[]): Vec => [round(values[0]), round(values[1]), round(values[2])]

test('P00 · the viewport and the motion-sample API agree on Step forward at 0, 1 and 2 s, at the loop seam and at a STEP key', async ({ page }, testInfo) => {
  test.setTimeout(120_000)
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = `p00-${testInfo.project.name}`
  const projectName = `P00 playback ${testInfo.project.name}`
  const original = ((await (await page.request.get('/api/projects')).json()) as ProjectRow[]).find(project => project.isActive)!
  const created = await (await page.request.post('/api/projects', { headers, data: {
    name: projectName, production: projectName, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1920, deliveryHeight: 1080,
  } })).json() as ProjectRow
  await page.request.post(`/api/projects/${created.id}/activate`, { headers })

  try {
    const figure = await importModel(page, fixture('rigged-figure.glb'), `${label}-figure`)
    const clips = await importModel(page, fixture('clip-arm-raise.glb'), `${label}-clips`)
    const stepClips = await importModel(page, fixture('clip-step-keys.glb'), `${label}-step`)
    const prop = await importModel(page, fixture('asymmetric-block.glb'), `${label}-prop`)

    const scene = await (await page.request.post('/api/scenes', { headers, data: { name: 'P00 playback' } })).json() as { id: string }
    const clip = (clipAssetId: string, clipName: string, loop: boolean, rootMotion: string) =>
      ({ clipAssetId, clipName, start: 0, end: 2, speed: 1, time: 0, loop, rootMotion })
    const instance = (name: string, assetId: string, x: number, extra: object) =>
      ({ id: crypto.randomUUID(), assetId, name, position: [x, 0, 0], rotation: [0, 0, 0], scale: [1, 1, 1], ...extra })
    const instances = [
      instance('Hold', figure, -4, { clip: clip(clips, 'Step forward', false, 'Hold') }),
      instance('Offset', figure, -2, { clip: clip(clips, 'Step forward', false, 'Offset') }),
      instance('Loop Offset', figure, 0, { clip: clip(clips, 'Step forward', true, 'Offset') }),
      instance('Step key Offset', figure, 2, { clip: clip(stepClips, 'Step forward STEP', false, 'Offset') }),
      instance('Arm step key', figure, 4, { clip: clip(stepClips, 'Arm raise STEP', false, 'Hold') }),
      // A three-second rigid part makes the scene run past 2 s, so the seam can be probed after it.
      instance('Clock', prop, 7, { motion: { pivot: [0, 0, 0], axis: 'Y', fromRadians: 0, toRadians: 1, seconds: 3, pingPong: false } }),
    ]
    const saved = await page.request.put(`/api/scenes/${scene.id}`, { headers, data: {
      expectedVersion: 1, name: 'P00 playback',
      camera: { yaw: 0.2, pitch: 0.25, distance: 14, target: [0, 1, 0], fieldOfView: 40 },
      environment: { keyIntensity: 2.2, keyYaw: 0.8, keyPitch: 0.9, ambientIntensity: 1.4 },
      instances,
    } })
    expect(saved.ok(), await saved.text()).toBe(true)
    const clipInstances = instances.filter(item => 'clip' in item) as (typeof instances[number] & { clip: ReturnType<typeof clip> })[]

    const stage = page.getByTestId('scene-stage')
    const motion = page.getByTestId('scene-motion')
    const notPosed = async () => {
      const posed = JSON.parse((await stage.evaluate(node => node.dataset.posed)) ?? '{}') as Record<string, number[]>
      return instances.filter(item => !(item.id in posed)).map(item => item.name)
    }
    // Observed race: a model's load callback redraws without re-posing, so a
    // model that arrives after its clip file stays in its rest pose, and is
    // missing from data-posed, until the playhead moves. It is recorded per
    // opening, not pinned either way, because the load order varies.
    const openings: { opening: string; notPosedFiveSecondsAfterLoad: string[]; nudgedPlayhead: boolean }[] = []
    const openScene = async (opening: string) => {
      await page.goto('/')
      await page.getByRole('button', { name: 'Scene', exact: true }).click()
      const picker = page.getByLabel('Open scene')
      if (await picker.isVisible()) await picker.selectOption(scene.id)
      await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')
      await expect.poll(async () => stage.evaluate(node => node.dataset.skinned), { timeout: 30_000 }).toBe('5')
      const late = await expect.poll(notPosed, { timeout: 5_000 }).toEqual([]).then(() => [] as string[], () => notPosed())
      openings.push({ opening, notPosedFiveSecondsAfterLoad: late, nudgedPlayhead: late.length > 0 })
      if (late.length > 0) {
        await motion.getByLabel('Playback time').fill('0.05')
        await expect(page.getByTestId('scene-playhead')).toContainText('0.05 s')
      }
      // Every clip file and the rigid prop must be posed before anything is measured.
      await expect.poll(notPosed, { timeout: 30_000, message: 'objects not yet posed by the viewport' }).toEqual([])
    }
    const posedAt = async (time: number) => {
      await motion.getByLabel('Playback time').fill(String(time))
      await expect(page.getByTestId('scene-playhead')).toContainText(`${time.toFixed(2)} s`)
      // Read until two consecutive frames agree.
      let previous = ''
      await expect.poll(async () => {
        const current = (await stage.evaluate(node => node.dataset.posed)) ?? ''
        const settled = current !== '' && current === previous
        previous = current
        return settled
      }).toBe(true)
      return JSON.parse(previous) as Record<string, number[]>
    }
    const sample = async (id: string, time: number) =>
      page.request.get(`/api/scenes/${scene.id}/instances/${id}/motion-sample?time=${time}`)

    await openScene('first')
    const rows: Row[] = []
    for (const time of times) {
      const posed = await posedAt(time)
      for (const item of clipInstances) {
        const response = await sample(item.id, time)
        const row: Row = {
          instance: item.name, time, rootMotion: item.clip.rootMotion, loop: item.clip.loop, clip: item.clip.clipName,
          viewport: vec(posed[item.id]), apiStatus: response.status(),
        }
        if (response.ok()) {
          const body = await response.json() as { position: number[]; rootOffset: number[]; joints: { bone: string; position: number[] }[] }
          const hand = body.joints.find(joint => joint.bone === 'LeftHand')!.position
          // Identity rotation and unit scale: world = object position + model-space joint, composed once.
          row.apiWorld = vec([body.position[0] + hand[0], body.position[1] + hand[1], body.position[2] + hand[2]])
          row.apiObjectTravel = vec([body.position[0] - item.position[0], body.position[1], body.position[2]])
          row.apiRootOffset = vec(body.rootOffset)
          row.deltaMm = vec(row.viewport!.map((value, axis) => (value - row.apiWorld![axis]) * 1000))
          row.withinOneMm = row.deltaMm.every(value => Math.abs(value) <= 1)
        }
        rows.push(row)
      }
    }

    // A backward seek, then the scene reopened: the same time draws the same pose.
    const firstAtOne = Object.fromEntries(rows.filter(row => row.time === 1).map(row => [row.instance, row.viewport]))
    const backward = await posedAt(1)
    const backwardAtOne = Object.fromEntries(clipInstances.map(item => [item.name, vec(backward[item.id])]))
    await page.reload()
    await openScene('after reload')
    const reopened = await posedAt(1)
    const reopenedAtOne = Object.fromEntries(clipInstances.map(item => [item.name, vec(reopened[item.id])]))

    const first = rows.find(row => row.withinOneMm === false)
    const evidence = {
      project: testInfo.project.name, units: 'm (delta in mm)', landmark: 'LeftHand world position',
      controlStepSeconds: 0.05, rows, firstMismatch: first ?? null,
      backwardSeekAtOne: backwardAtOne, reopenedAtOne, openings,
      notObservedInBrowser: ['pelvis and foot world positions', 'object transform (instance travel)', 'local root translation', 'blocking description', 'exact-frame capture'],
    }
    await testInfo.attach('p00-playback.json', { body: JSON.stringify(evidence, null, 2), contentType: 'application/json' })
    console.log(`P00 playback ${testInfo.project.name}: ${JSON.stringify(evidence)}`)

    const at = (instance: string, time: number) => rows.find(row => row.instance === instance && row.time === time)!

    // Backward seek and reopening draw exactly what the forward sweep drew.
    expect(backwardAtOne).toEqual(firstAtOne)
    expect(reopenedAtOne).toEqual(firstAtOne)

    // Offset: the API moves the object and the viewport moves the root bone;
    // the hand lands in the same world place at 0, 1 and 2 s.
    for (const time of [0, 1, 2]) expect(at('Offset', time).withinOneMm, `Offset at ${time} s`).toBe(true)
    // Hold: the API keeps the object and the root still. The viewport plays the
    // root translation through the mixer anyway, so the drawn hand travels.
    expect(at('Hold', 0).withinOneMm).toBe(true)
    expect(at('Hold', 1).deltaMm![2]).toBeCloseTo(300, 0)
    expect(at('Hold', 2).deltaMm![2]).toBeCloseTo(600, 0)
    // Loop seam: either side agrees; on the seam the viewport's modulo clock
    // draws the start while the API answers with the end pose.
    expect(at('Loop Offset', 1.95).withinOneMm).toBe(true)
    expect(at('Loop Offset', 2.05).withinOneMm).toBe(true)
    expect(at('Loop Offset', 2).deltaMm![2]).toBeCloseTo(-600, 0)
    // Non-looping clips past their end: the API refuses, the viewport holds.
    expect(at('Offset', 2.05).apiStatus).toBe(400)
    expect(at('Hold', 2.05).apiStatus).toBe(400)
    expect(at('Offset', 2.05).viewport).toEqual(at('Offset', 2).viewport)
    // STEP key: either side agrees; on the key the viewport takes the key's own
    // value (0.30 m, as glTF requires) and the API takes the previous one (0 m).
    expect(at('Step key Offset', 0.95).withinOneMm).toBe(true)
    expect(at('Step key Offset', 1.05).withinOneMm).toBe(true)
    expect(at('Step key Offset', 1).deltaMm![2]).toBeCloseTo(300, 0)
    expect(at('Arm step key', 0.95).withinOneMm).toBe(true)
    expect(at('Arm step key', 1.05).withinOneMm).toBe(true)
    expect(at('Arm step key', 1).withinOneMm).toBe(false)
    expect(at('Arm step key', 1).viewport).toEqual(at('Arm step key', 1.05).viewport)
  } finally {
    await page.request.post(`/api/projects/${original.id}/activate`, { headers })
    const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
    const mine = projects.find(project => project.name === projectName)
    if (mine) await page.request.delete(`/api/projects/${mine.id}?acceptRatifiedLoss=true`, { headers })
  }
  verifyConsole()
})
