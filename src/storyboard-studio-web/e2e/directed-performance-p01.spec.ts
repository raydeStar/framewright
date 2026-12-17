import { expect, test, type Page } from '@playwright/test'
import { createHash } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { crc32, inflateRawSync } from 'node:zlib'

/**
 * P01 · one character moves the same way everywhere (docs/goals/directed-performance.md,
 * section 4, "Preview", and section 7).
 *
 * The real scene viewport, the scene's motion evaluation and an exact-frame
 * still capture are asked about the same objects at the same scene time. The
 * viewport publishes, per moving object, its scene position, its place in its
 * clip, and the world positions of the joints named in `data-watch-bones`
 * (`data-motion`); a capture keeps what its frame was rendered with
 * (`data-captured`). Pelvis, hand and foot are compared with the object, not
 * one track, within 1 mm, then again after a backward seek, after reopening,
 * and for a legacy scene brought in from a package written before scene motion.
 *
 * The Playback time control moves in 0.05 s steps, so the seam and the STEP
 * key are probed at 0.05 s either side. Every measurement is attached as
 * p01-playback.json.
 */
type ProjectRow = { id: string; name: string; isActive: boolean }
type Vec = [number, number, number]
type Drawn = { kind: string; version?: number; clipTime?: number; cycle?: number; phase?: string; position: Vec; bones: Record<string, Vec> }
type Sample = {
  instanceId: string; instanceName: string; kind: string; position: Vec; clipTime?: number; cycle?: number; phase?: string; motionVersion?: number
  joints: { bone: string; worldPosition?: Vec | null }[]
}
type Row = {
  instance: string; time: number; version?: number; drawn?: Drawn; api: { position: Vec; clipTime?: number; cycle?: number; phase?: string; bones: Record<string, Vec> }
  maxDeltaMm: number; clockAgrees: boolean
}

const fixture = (name: string) => fileURLToPath(new URL(`../../../fixtures/glb/${name}`, import.meta.url))
const headers = { 'X-Storyboard-Studio': '1' }
const landmarks = ['Hips', 'LeftHand', 'LeftFoot']
const times = [0, 0.5, 0.95, 1, 1.05, 1.95, 2, 2.05, 2.5]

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

/** The entries of a project package (a plain zip, stored or deflated). */
function readZip(bytes: Buffer) {
  let end = bytes.length - 22
  while (end >= 0 && bytes.readUInt32LE(end) !== 0x06054b50) end--
  const files = new Map<string, Buffer>()
  let offset = bytes.readUInt32LE(end + 16)
  for (let index = 0; index < bytes.readUInt16LE(end + 10); index++) {
    const method = bytes.readUInt16LE(offset + 10)
    const size = bytes.readUInt32LE(offset + 20)
    const nameLength = bytes.readUInt16LE(offset + 28)
    const local = bytes.readUInt32LE(offset + 42)
    const name = bytes.subarray(offset + 46, offset + 46 + nameLength).toString('utf8')
    const start = local + 30 + bytes.readUInt16LE(local + 26) + bytes.readUInt16LE(local + 28)
    const data = bytes.subarray(start, start + size)
    files.set(name, method === 0 ? Buffer.from(data) : inflateRawSync(data))
    offset += 46 + nameLength + bytes.readUInt16LE(offset + 30) + bytes.readUInt16LE(offset + 32)
  }
  return files
}

/** A stored (uncompressed) zip of the given entries. */
function writeZip(files: Map<string, Buffer>) {
  const parts: Buffer[] = []
  const central: Buffer[] = []
  const dosDate = ((2026 - 1980) << 9) | (12 << 5) | 17
  let offset = 0
  for (const [name, data] of files) {
    const nameBytes = Buffer.from(name, 'utf8')
    const crc = crc32(data)
    const local = Buffer.alloc(30)
    local.writeUInt32LE(0x04034b50, 0); local.writeUInt16LE(20, 4); local.writeUInt16LE(0x0800, 6)
    local.writeUInt16LE(dosDate, 12); local.writeUInt32LE(crc, 14); local.writeUInt32LE(data.length, 18); local.writeUInt32LE(data.length, 22)
    local.writeUInt16LE(nameBytes.length, 26)
    parts.push(local, nameBytes, data)
    const entry = Buffer.alloc(46)
    entry.writeUInt32LE(0x02014b50, 0); entry.writeUInt16LE(20, 4); entry.writeUInt16LE(20, 6); entry.writeUInt16LE(0x0800, 8)
    entry.writeUInt16LE(dosDate, 14); entry.writeUInt32LE(crc, 16); entry.writeUInt32LE(data.length, 20); entry.writeUInt32LE(data.length, 24)
    entry.writeUInt16LE(nameBytes.length, 28); entry.writeUInt32LE(offset, 42)
    central.push(entry, nameBytes)
    offset += 30 + nameBytes.length + data.length
  }
  const centralSize = central.reduce((sum, part) => sum + part.length, 0)
  const end = Buffer.alloc(22)
  end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(files.size, 8); end.writeUInt16LE(files.size, 10)
  end.writeUInt32LE(centralSize, 12); end.writeUInt32LE(offset, 16)
  return Buffer.concat([...parts, ...central, end])
}

/** The same package as one written before scene motion: no motion version on any scene object. */
function withoutMotionVersions(pack: Buffer) {
  const files = readZip(pack)
  const manifest = JSON.parse(files.get('production-manifest.json')!.toString('utf8')) as { sceneInstances: Record<string, unknown>[] }
  let stripped = 0
  for (const row of manifest.sceneInstances) if ('clipMotionVersion' in row) { delete row.clipMotionVersion; stripped++ }
  files.set('production-manifest.json', Buffer.from(JSON.stringify(manifest), 'utf8'))
  files.delete('package-inventory.json')
  const sorted = new Map([...files.entries()].sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0)))
  sorted.set('package-inventory.json', Buffer.from(JSON.stringify({
    schemaVersion: 1, generatedAt: new Date().toISOString(),
    entries: [...sorted.entries()].map(([path, data]) => ({ path, bytes: data.length, sha256: createHash('sha256').update(data).digest('hex') })),
  }), 'utf8'))
  return { zip: writeZip(sorted), stripped }
}

const round = (value: number) => Math.round(value * 10_000) / 10_000
const vec = (values: ArrayLike<number>): Vec => [round(values[0]), round(values[1]), round(values[2])]
const millimetres = (a: Vec, b: Vec) => Math.max(...a.map((value, axis) => Math.abs(value - b[axis]) * 1000))

function apiView(sample: Sample) {
  const bones: Record<string, Vec> = {}
  for (const joint of sample.joints) if (landmarks.includes(joint.bone) && joint.worldPosition) bones[joint.bone] = vec(joint.worldPosition)
  return { position: vec(sample.position), clipTime: sample.clipTime, cycle: sample.cycle, phase: sample.phase, bones }
}

function compare(instance: string, time: number, drawn: Drawn | undefined, sample: Sample): Row {
  const api = apiView(sample)
  let maxDeltaMm = Number.POSITIVE_INFINITY
  let clockAgrees = false
  if (drawn) {
    maxDeltaMm = Math.max(millimetres(drawn.position, api.position), ...landmarks.map(bone =>
      drawn.bones[bone] && api.bones[bone] ? millimetres(drawn.bones[bone], api.bones[bone]) : Number.POSITIVE_INFINITY))
    clockAgrees = Math.abs((drawn.clipTime ?? NaN) - (api.clipTime ?? NaN)) < 1e-4 && drawn.cycle === api.cycle && drawn.phase === api.phase
  }
  return { instance, time, version: drawn?.version, drawn, api, maxDeltaMm: round(maxDeltaMm), clockAgrees }
}

test('P01 · the viewport, the scene evaluation and an exact-frame capture agree on world pose and placement', async ({ page }, testInfo) => {
  test.setTimeout(240_000)
  const verifyConsole = failOnConsoleErrors(page, [/due to access control checks/, /TypeError: Load failed/])
  const label = `p01-${testInfo.project.name}`
  const projectName = `P01 playback ${testInfo.project.name}`
  const original = ((await (await page.request.get('/api/projects')).json()) as ProjectRow[]).find(project => project.isActive)!
  const created = await (await page.request.post('/api/projects', { headers, data: {
    name: projectName, production: projectName, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1280, deliveryHeight: 720,
  } })).json() as ProjectRow
  await page.request.post(`/api/projects/${created.id}/activate`, { headers })
  let importedProject: string | undefined

  try {
    const figure = await importModel(page, fixture('rigged-figure.glb'), `${label}-figure`)
    const clips = await importModel(page, fixture('clip-arm-raise.glb'), `${label}-clips`)
    const stepClips = await importModel(page, fixture('clip-step-keys.glb'), `${label}-step`)
    const prop = await importModel(page, fixture('asymmetric-block.glb'), `${label}-prop`)
    const shot = await (await page.request.post('/api/shots', { headers, data: {
      code: 'SH-010', title: 'Step forward', description: 'One figure steps forward.', durationFrames: 72,
      camera: '', action: '', referenceIds: [], constraints: [],
    } })).json() as { id: string }

    const scene = await (await page.request.post('/api/scenes', { headers, data: { name: 'P01 playback' } })).json() as { id: string }
    const clip = (clipAssetId: string, clipName: string, rootMotion: string, extra: object = {}) =>
      ({ clipAssetId, clipName, start: 0, end: 2, speed: 1, time: 0, loop: false, rootMotion, ...extra })
    const instance = (name: string, assetId: string, x: number, extra: object) =>
      ({ id: crypto.randomUUID(), assetId, name, position: [x, 0, 0], rotation: [0, 0, 0], scale: [1, 1, 1], ...extra })
    const instances = [
      instance('Hold', figure, -7, { clip: clip(clips, 'Step forward', 'Hold') }),
      instance('Offset', figure, -5, { clip: clip(clips, 'Step forward', 'Offset') }),
      instance('Loop Offset', figure, -3, { clip: clip(clips, 'Step forward', 'Offset', { loop: true }) }),
      // Turned a quarter about Y and doubled: its travel runs along scene +X at twice the length.
      instance('Turned', figure, -1, { rotation: [0, Math.PI / 2, 0], scale: [2, 2, 2], clip: clip(clips, 'Step forward', 'Offset') }),
      instance('Trimmed', figure, 2, { clip: clip(clips, 'Step forward', 'Offset', { start: 0.5, time: 0.5 }) }),
      // A shortened clip inside the three-second shot: it ends at 1 s and holds.
      instance('Shortened', figure, 4, { clip: clip(clips, 'Step forward', 'Offset', { end: 1 }) }),
      instance('Step key', figure, 6, { clip: clip(stepClips, 'Step forward STEP', 'Offset') }),
      instance('Arm step key', figure, 8, { clip: clip(stepClips, 'Arm raise STEP', 'Hold') }),
      // A three-second rigid part makes the scene run past 2 s.
      instance('Clock', prop, 11, { motion: { pivot: [0, 0, 0], axis: 'Y', fromRadians: 0, toRadians: 1, seconds: 3, pingPong: false } }),
    ]
    const saved = await page.request.put(`/api/scenes/${scene.id}`, { headers, data: {
      expectedVersion: 1, name: 'P01 playback',
      camera: { yaw: 0.2, pitch: 0.25, distance: 20, target: [1, 1, 0], fieldOfView: 40 },
      environment: { keyIntensity: 2.2, keyYaw: 0.8, keyPitch: 0.9, ambientIntensity: 1.4 },
      instances,
    } })
    expect(saved.ok(), await saved.text()).toBe(true)
    const clipNames = instances.filter(item => 'clip' in item).map(item => item.name)

    const stage = page.getByTestId('scene-stage')
    const motion = page.getByTestId('scene-motion')
    const drawnNow = async () => JSON.parse((await stage.evaluate(node => node.dataset.motion)) ?? '{}') as Record<string, Drawn>
    // P00 found that a model arriving after its clip stayed in its rest pose
    // until the playhead moved. Every opening is recorded and must now be posed
    // without anyone touching the playhead.
    const openings: { opening: string; notPosedTenSecondsAfterLoad: string[] }[] = []
    const openScene = async (opening: string, sceneId: string, count: { skinned: string; moving: number }) => {
      await page.goto('/')
      await page.getByRole('button', { name: 'Scene', exact: true }).click()
      const picker = page.getByLabel('Open scene')
      if (await picker.isVisible()) await picker.selectOption(sceneId)
      await expect(page.getByTestId('scene-viewport')).toHaveAttribute('data-state', 'ready')
      await expect.poll(async () => stage.evaluate(node => node.dataset.skinned), { timeout: 30_000 }).toBe(count.skinned)
      await stage.evaluate((node, bones) => { node.dataset.watchBones = bones }, landmarks.join(','))
      const posedCount = async () => Object.keys(await drawnNow()).length
      const late = await expect.poll(posedCount, { timeout: 10_000 }).toBe(count.moving).then(() => 0, () => posedCount())
      openings.push({ opening, notPosedTenSecondsAfterLoad: late === 0 ? [] : [`${count.moving - late} of ${count.moving}`] })
      // The watched joints are published from the next drawn time on; every
      // sweep then starts from a time other than this one.
      await motion.getByLabel('Playback time').fill('0.05')
      await expect(page.getByTestId('scene-playhead')).toContainText('0.05 s')
    }
    const drawnAt = async (time: number) => {
      await motion.getByLabel('Playback time').fill(String(time))
      await expect(page.getByTestId('scene-playhead')).toContainText(`${time.toFixed(2)} s`)
      // Read until two consecutive frames agree and carry every watched joint.
      let previous = ''
      await expect.poll(async () => {
        const current = (await stage.evaluate(node => node.dataset.motion)) ?? ''
        const settled = current !== '' && current === previous && current.includes('LeftFoot')
        previous = current
        return settled
      }, { message: `the viewport did not settle at ${time} s with every watched joint` }).toBe(true)
      return JSON.parse(previous) as Record<string, Drawn>
    }
    const evaluate = async (sceneId: string, time: number) => {
      const response = await page.request.get(`/api/scenes/${sceneId}/motion-evaluation?time=${time}`)
      expect(response.ok(), await response.text()).toBe(true)
      return ((await response.json()) as { instances: Sample[] }).instances
    }
    const sweep = async (sceneId: string, at: number[], names: string[]) => {
      const rows: Row[] = []
      for (const time of at) {
        const drawn = await drawnAt(time)
        for (const sample of await evaluate(sceneId, time)) {
          if (!names.includes(sample.instanceName)) continue
          rows.push(compare(sample.instanceName, time, drawn[sample.instanceId], sample))
        }
      }
      return rows
    }

    await openScene('first', scene.id, { skinned: '8', moving: 9 })
    // The page itself must never ask the server where things are while it
    // plays: the viewport evaluates motion locally. The test's own API calls
    // go through page.request and are not page traffic.
    const pageMotionRequests: string[] = []
    page.on('request', request => { if (/motion-(sample|evaluation)/.test(request.url())) pageMotionRequests.push(request.url()) })
    const rows = await sweep(scene.id, times, clipNames)
    await page.screenshot({ path: testInfo.outputPath('p01-scene-at-2.5s.png') })

    // Ordinary playback: Play runs the scene clock and draws each frame.
    const playheadText = async () => (await page.getByTestId('scene-playhead').textContent()) ?? ''
    await motion.getByLabel('Playback time').fill('0')
    await expect(page.getByTestId('scene-playhead')).toContainText('0.00 s')
    await page.getByTestId('scene-play').click()
    await expect.poll(async () => parseFloat(await playheadText()), { timeout: 10_000 }).toBeGreaterThan(1.2)
    await page.getByTestId('scene-play').click()
    const playedTo = parseFloat(await playheadText())

    // The strict single-object sample keeps its range error; a loop never ends.
    const byName = Object.fromEntries(instances.map(item => [item.name, item.id]))
    const strict = async (name: string, time: number) =>
      (await page.request.get(`/api/scenes/${scene.id}/instances/${byName[name]}/motion-sample?time=${time}`)).status()
    const strictStatuses = {
      offsetAt205: await strict('Offset', 2.05), shortenedAt105: await strict('Shortened', 1.05), loopAt25: await strict('Loop Offset', 2.5),
    }

    // A backward seek draws exactly what the forward sweep drew.
    const backward = await sweep(scene.id, [1], clipNames)

    // An exact-frame still at 1 s, through the ordinary Render still button,
    // with the playhead left elsewhere so the capture must pose its own time.
    // The page moves to Review once the still is stored, so the frame's record
    // is kept as it is written.
    await drawnAt(2.5)
    await stage.evaluate(node => {
      const target = window as unknown as { p01Captured?: string }
      new MutationObserver(() => { if (node.dataset.captured) target.p01Captured = node.dataset.captured })
        .observe(node, { attributes: true, attributeFilter: ['data-captured'] })
    })
    const shotSetup = page.getByTestId('scene-shot')
    await shotSetup.getByLabel('Scene shot').selectOption(shot.id)
    await shotSetup.getByLabel('Shot still time').fill('1')
    await shotSetup.getByRole('button', { name: 'Render still for review' }).click()
    await expect(page.getByTestId('review-workspace')).toBeVisible({ timeout: 30_000 })
    const captured = JSON.parse(await page.evaluate(() => (window as unknown as { p01Captured?: string }).p01Captured ?? '{}')) as
      { time: number; motion: Record<string, Drawn> }
    const capturedAtOne = (await evaluate(scene.id, captured.time)).filter(sample => clipNames.includes(sample.instanceName))
      .map(sample => compare(sample.instanceName, captured.time, captured.motion[sample.instanceId], sample))
    const stills = await (await page.request.get(`/api/scenes/${scene.id}/shot-stills`)).json() as { id: string; stillTime: number }[]
    const blocking = await (await page.request.get(`/api/scene-stills/${stills[0].id}/blocking`)).json() as
      { objects: { name: string; placedAt: number | null }[]; contract: string }
    const placedAt = Object.fromEntries(blocking.objects.map(item => [item.name, item.placedAt]))

    // Reopened, the same time draws the same.
    await page.reload()
    await openScene('after reload', scene.id, { skinned: '8', moving: 9 })
    const reopened = await sweep(scene.id, [1], clipNames)

    // A scene from before scene motion: the same project, exported, its
    // package stripped of every motion version, and imported as a new project.
    const pack = Buffer.from(await (await page.request.get('/api/export/working-package')).body())
    const legacyPack = withoutMotionVersions(pack)
    const imported = await page.request.post('/api/projects/import', {
      multipart: { file: { name: `${label}-legacy.zip`, mimeType: 'application/zip', buffer: legacyPack.zip } },
    })
    expect(imported.ok(), await imported.text()).toBe(true)
    importedProject = ((await imported.json()) as { projectId: string }).projectId
    await page.request.post(`/api/projects/${importedProject}/activate`, { headers })
    const legacyScenes = await (await page.request.get('/api/scenes')).json() as { id: string; name: string }[]
    const legacyScene = legacyScenes.find(item => item.name === 'P01 playback')!
    await openScene('legacy package', legacyScene.id, { skinned: '8', moving: 9 })
    const legacy = await sweep(legacyScene.id, [0, 1, 2], clipNames)

    // The artist moves one legacy binding over to scene motion, by hand.
    await page.getByTestId('scene-objects').getByRole('button', { name: /^Offset/ }).click()
    const legacyNote = page.getByTestId('scene-clip-legacy')
    await expect(legacyNote).toBeVisible()
    await legacyNote.scrollIntoViewIfNeeded()
    await page.screenshot({ path: testInfo.outputPath('p01-legacy-notice.png') })
    await legacyNote.getByRole('button', { name: 'Use scene motion' }).click()
    await page.getByTestId('scene-save').click()
    await expect(page.getByTestId('scene-save')).toBeDisabled()
    await expect(legacyNote).toHaveCount(0)
    const movedOver = await sweep(legacyScene.id, [1], ['Offset', 'Hold'])

    const evidence = {
      project: testInfo.project.name, units: 'm (deltas in mm)', landmarks, controlStepSeconds: 0.05,
      rows, strictStatuses, backward, captured: { time: captured.time, rows: capturedAtOne }, blockingPlacedAt: placedAt,
      reopened, legacyPackageStripped: legacyPack.stripped, legacy, movedOver, openings,
      playback: { playedTo, pageMotionRequests },
    }
    await testInfo.attach('p01-playback.json', { body: JSON.stringify(evidence, null, 2), contentType: 'application/json' })
    console.log(`P01 playback ${testInfo.project.name}: ${JSON.stringify({ ...evidence, rows: rows.map(row => [row.instance, row.time, row.maxDeltaMm, row.clockAgrees]) })}`)

    const at = (list: Row[], name: string, time: number) => list.find(row => row.instance === name && row.time === time)!

    // Every probe agrees within 1 mm on the object and on the pelvis, hand and foot, and on the clock.
    const sweeps = { forward: rows, backward, captured: capturedAtOne, reopened, legacy, movedOver }
    for (const [sweepName, list] of Object.entries(sweeps))
      for (const row of list) {
        expect(row.maxDeltaMm, `${sweepName}: ${row.instance} at ${row.time} s`).toBeLessThanOrEqual(1)
        expect(row.clockAgrees, `${sweepName}: ${row.instance} clock at ${row.time} s`).toBe(true)
      }
    expect(rows.every(row => row.version === 2)).toBe(true)
    expect(openings.every(item => item.notPosedTenSecondsAfterLoad.length === 0), JSON.stringify(openings)).toBe(true)
    // Playing ran forward and the page asked the server for no motion at all.
    expect(playedTo).toBeGreaterThan(1.2)
    expect(pageMotionRequests).toEqual([])

    // The numbers themselves, worked out by hand from the fixture.
    expect(at(rows, 'Hold', 1).api.position).toEqual([-7, 0, 0])
    expect(at(rows, 'Hold', 1).api.bones.Hips).toEqual([-7, 0.95, 0])
    expect(at(rows, 'Offset', 1).api.position).toEqual([-5, 0, 0.3])
    expect(at(rows, 'Offset', 2).api.position).toEqual([-5, 0, 0.6])
    expect(at(rows, 'Offset', 2).api.bones.Hips).toEqual([-5, 0.95, 0.6])
    expect([at(rows, 'Offset', 2.5).api.phase, at(rows, 'Offset', 2.5).api.position]).toEqual(['Holding', [-5, 0, 0.6]])
    expect([at(rows, 'Loop Offset', 2).api.cycle, at(rows, 'Loop Offset', 2).api.clipTime, at(rows, 'Loop Offset', 2).api.position]).toEqual([1, 0, [-3, 0, 0.6]])
    expect(at(rows, 'Loop Offset', 2.5).api.position).toEqual([-3, 0, 0.75])
    expect(at(rows, 'Turned', 1).api.position).toEqual([-0.4, 0, 0])
    expect(at(rows, 'Turned', 1).api.bones.Hips).toEqual([-0.4, 1.9, 0])
    expect([at(rows, 'Trimmed', 0).api.clipTime, at(rows, 'Trimmed', 0).api.position]).toEqual([0.5, [2, 0, 0]])
    expect(at(rows, 'Trimmed', 1).api.position).toEqual([2, 0, 0.3])
    expect([at(rows, 'Shortened', 2.5).api.phase, at(rows, 'Shortened', 2.5).api.position]).toEqual(['Holding', [4, 0, 0.3]])
    expect(at(rows, 'Step key', 0.95).api.position).toEqual([6, 0, 0])
    expect(at(rows, 'Step key', 1).api.position).toEqual([6, 0, 0.3])
    expect(at(rows, 'Arm step key', 1).api.bones.LeftHand).toEqual(at(rows, 'Arm step key', 1.05).api.bones.LeftHand)
    expect(at(rows, 'Arm step key', 1).api.bones.LeftHand).not.toEqual(at(rows, 'Arm step key', 0.95).api.bones.LeftHand)
    expect(strictStatuses).toEqual({ offsetAt205: 400, shortenedAt105: 400, loopAt25: 200 })

    // Backward, reopened and captured, 1 s draws what the forward sweep drew.
    for (const list of [backward, reopened, capturedAtOne])
      for (const row of list) expect(row.drawn, `${row.instance}`).toEqual(at(rows, row.instance, 1).drawn)
    expect(captured.time).toBe(1)
    expect(stills[0].stillTime).toBe(1)
    // The blocking description places the advancing characters where the still shows them.
    for (const name of ['Offset', 'Loop Offset', 'Turned', 'Trimmed', 'Shortened', 'Step key']) expect(placedAt[name], name).toBe(1)
    // Characters playing in place keep their saved placement (the service leaves a null out).
    for (const name of ['Hold', 'Arm step key']) {
      expect(Object.keys(placedAt), name).toContain(name)
      expect(placedAt[name] ?? null, name).toBeNull()
    }

    // The legacy scene plays exactly as it was drawn: travel inside the pose,
    // every object where it was saved, Hold and Offset alike.
    expect(legacyPack.stripped).toBe(9)
    expect(legacy.every(row => row.version === 1)).toBe(true)
    expect(at(legacy, 'Offset', 1).api.position).toEqual([-5, 0, 0])
    expect(at(legacy, 'Offset', 1).api.bones.Hips).toEqual([-5, 0.95, 0.3])
    expect(at(legacy, 'Hold', 1).api.bones.Hips).toEqual([-7, 0.95, 0.3])
    expect(at(movedOver, 'Offset', 1).version).toBe(2)
    expect(at(movedOver, 'Offset', 1).api.position).toEqual([-5, 0, 0.3])
    expect(at(movedOver, 'Hold', 1).version).toBe(1)
  } finally {
    await page.request.post(`/api/projects/${original.id}/activate`, { headers })
    const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
    for (const project of projects.filter(item => item.id === importedProject || item.name === projectName))
      await page.request.delete(`/api/projects/${project.id}?acceptRatifiedLoss=true`, { headers })
  }
  verifyConsole()
})
