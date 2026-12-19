import { expect, test, type Locator, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { inflateSync } from 'node:zlib'

/**
 * A graphics driver update, a driver reset or WebKit evicting an old context
 * takes a 3D view's drawing context away. The browser gives it back only to a
 * page that asks for it, and then everything the GPU held is gone: these
 * journeys hold the model and scene views to drawing the same picture again
 * from what they already have, and to offering a way back when the context is
 * never returned.
 *
 * The loss is the browser's own, through WEBGL_lose_context, so the view hears
 * exactly the events a real reset sends; only the timing is the test's.
 */

const block = fileURLToPath(new URL('../../../fixtures/glb/asymmetric-block.glb', import.meta.url))

/**
 * A copy of the fixture with its own bytes, so each test in each browser
 * project imports its own model rather than finding another test's copy.
 */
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

function failOnConsoleErrors(page: Page, allowed: RegExp[] = []) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
}

/** Every request for a stored model file from now on, so a view that fetched its model again is caught. */
function watchModelDownloads(page: Page) {
  const seen: string[] = []
  page.on('request', request => {
    const path = new URL(request.url()).pathname
    if (/^\/api\/assets\/[^/]+\/content$/.test(path)) seen.push(path)
  })
  return seen
}

/**
 * Takes the stage's drawing context away as a driver reset does. The handle
 * that gives it back is kept on the page: a lost context offers no extensions.
 */
const loseGraphics = (stage: Locator) => stage.locator('canvas').evaluate(canvas => {
  const context = (canvas as HTMLCanvasElement).getContext('webgl2')
  const reset = context?.getExtension('WEBGL_lose_context')
  if (!context || !reset) throw new Error('This browser cannot take a graphics context away.')
  ;(window as unknown as { graphicsReset: WEBGL_lose_context }).graphicsReset = reset
  reset.loseContext()
})

/** Gives the context back, as the browser does once the device has come back. */
const restoreGraphics = (page: Page) => page.evaluate(() => {
  (window as unknown as { graphicsReset: WEBGL_lose_context }).graphicsReset.restoreContext()
})

/**
 * Counts every context released on purpose through WEBGL_lose_context, the
 * test's own and the view's. A view lets its context go only when it closes:
 * a view that forced a loss while recovering from one would be counted here.
 * The extension has no global interface, so its prototype is reached through
 * the first one handed out.
 */
const countContextReleases = (page: Page) => page.addInitScript(() => {
  const counter = window as unknown as { contextReleases: number }
  counter.contextReleases = 0
  const counted = new WeakSet<object>()
  const getExtension = WebGL2RenderingContext.prototype.getExtension
  WebGL2RenderingContext.prototype.getExtension = function (this: WebGL2RenderingContext, name: string) {
    const extension = getExtension.call(this, name)
    if (name === 'WEBGL_lose_context' && extension) {
      const prototype = Object.getPrototypeOf(extension) as WEBGL_lose_context
      if (!counted.has(prototype)) {
        counted.add(prototype)
        const loseContext = prototype.loseContext
        prototype.loseContext = function (this: WEBGL_lose_context) { counter.contextReleases++; return loseContext.call(this) }
      }
    }
    return extension
  } as typeof getExtension
})
const contextReleases = (page: Page) => page.evaluate(() => (window as unknown as { contextReleases: number }).contextReleases)

/** The picture inside a stage, without its rounded frame and focus ring. */
async function pictureOf(stage: Locator) {
  await stage.scrollIntoViewIfNeeded()
  const box = (await stage.boundingBox())!
  const frame = 14
  return stage.page().screenshot({
    clip: { x: box.x + frame, y: box.y + frame, width: box.width - frame * 2, height: box.height - frame * 2 },
  })
}

/** That picture once it has stopped changing: both views draw on demand, so a finished picture holds still. */
async function settled(stage: Locator) {
  let previous: Buffer | undefined
  for (let attempt = 0; attempt < 40; attempt++) {
    const shot = await pictureOf(stage)
    if (previous && shot.equals(previous)) return shot
    previous = shot
    await stage.page().waitForTimeout(150)
  }
  throw new Error('The view never came to rest.')
}

/** The pixels of a Playwright screenshot: plain 8-bit RGB or RGBA, anything else refused. */
function pixelsOf(png: Buffer) {
  let width = 0
  let height = 0
  let channels = 0
  const packed: Buffer[] = []
  for (let at = 8; at < png.length;) {
    const length = png.readUInt32BE(at)
    const kind = png.toString('latin1', at + 4, at + 8)
    const body = png.subarray(at + 8, at + 8 + length)
    if (kind === 'IHDR') {
      width = body.readUInt32BE(0)
      height = body.readUInt32BE(4)
      if (body[8] !== 8 || (body[9] !== 2 && body[9] !== 6) || body[12] !== 0)
        throw new Error(`A screenshot in a form this test does not read: depth ${body[8]}, colour type ${body[9]}, interlace ${body[12]}.`)
      channels = body[9] === 6 ? 4 : 3
    } else if (kind === 'IDAT') packed.push(body)
    at += 12 + length
  }
  const lines = inflateSync(Buffer.concat(packed))
  const stride = width * channels
  const data = Buffer.alloc(height * stride)
  for (let y = 0; y < height; y++) {
    const filter = lines[y * (stride + 1)]
    const line = y * (stride + 1) + 1
    const row = y * stride
    for (let x = 0; x < stride; x++) {
      const left = x >= channels ? data[row + x - channels] : 0
      const up = y > 0 ? data[row - stride + x] : 0
      const corner = x >= channels && y > 0 ? data[row - stride + x - channels] : 0
      let predicted = 0
      if (filter === 1) predicted = left
      else if (filter === 2) predicted = up
      else if (filter === 3) predicted = (left + up) >> 1
      else if (filter === 4) {
        const guess = left + up - corner
        const [byLeft, byUp, byCorner] = [Math.abs(guess - left), Math.abs(guess - up), Math.abs(guess - corner)]
        predicted = byLeft <= byUp && byLeft <= byCorner ? left : byUp <= byCorner ? up : corner
      }
      data[row + x] = (lines[line + x] + predicted) & 255
    }
  }
  return { width, height, channels, data }
}

/**
 * How much of a stage picture is lit surface rather than the dark floor and
 * background, and the middle brightness of that surface. A view that lost its
 * drawing shows no surface at all; one that lost only its lighting shows the
 * surface darker.
 */
function surfaceOf(picture: Buffer) {
  const { width, height, channels, data } = pixelsOf(picture)
  const seen: number[] = []
  let sampled = 0
  for (let y = 0; y < height; y += 3) {
    for (let x = 0; x < width; x += 3) {
      sampled++
      const at = (y * width + x) * channels
      const brightest = Math.max(data[at], data[at + 1], data[at + 2])
      // The floor, its grid and both backgrounds are darker than any lit face.
      if (brightest > 85) seen.push(brightest)
    }
  }
  seen.sort((a, b) => a - b)
  return { coverage: seen.length / sampled, value: seen[Math.floor(seen.length / 2)] ?? 0 }
}

/** The same picture, to within what redrawing the same scene on the same device can change. */
function expectSamePicture(seen: Buffer, expected: Buffer, when: string) {
  const [now, before] = [surfaceOf(seen), surfaceOf(expected)]
  const said = `${when}: surface ${now.coverage.toFixed(4)} at ${now.value}, expected ${before.coverage.toFixed(4)} at ${before.value}`
  expect(Math.abs(now.coverage - before.coverage), said).toBeLessThan(0.005)
  expect(Math.abs(now.value - before.value), said).toBeLessThanOrEqual(2)
}

async function importOwnBlock(page: Page, name: string) {
  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Asset library' })).toBeVisible()
  await page.locator('input[type="file"]').setInputFiles({
    name: `${name}.glb`, mimeType: 'model/gltf-binary', buffer: ownFixture(block, name),
  })
  await expect(page.getByText('1 asset imported into the library.')).toBeVisible()
}

test('a model view draws the same model again after the graphics device is reset, or offers to reopen', async ({ page }, testInfo) => {
  test.setTimeout(90_000)
  const verifyConsole = failOnConsoleErrors(page)
  const label = testInfo.project.name
  const name = `graphics-reset-model-${label}`
  await countContextReleases(page)
  await importOwnBlock(page, name)
  await page.getByRole('button', { name: /^Models/ }).click()
  await page.getByRole('button', { name: `Open ${name}` }).click()
  const viewer = page.getByTestId('model-viewer')
  const stage = page.getByTestId('model-stage')
  await expect(viewer).toHaveAttribute('data-state', 'ready')
  await expect(stage).toHaveAttribute('data-loaded-max', '2,1,0.75')
  // Opening a model also makes its library poster from the same file. Wait for
  // that read, so every read counted below is one the view itself made.
  const assets = await (await page.request.get('/api/assets')).json() as { id: string; kind: string; displayName: string }[]
  const assetId = assets.find(asset => asset.kind === 'Model' && asset.displayName === name)!.id
  await expect.poll(async () => (await (await page.request.get('/api/assets/posters')).json() as string[]).includes(assetId)).toBe(true)

  // The artist's own view: turned, and under the look-dev light, which is lit
  // mostly by a room the renderer drew into GPU memory and loses with it.
  await stage.focus()
  await stage.press('ArrowRight')
  await stage.press('ArrowUp')
  await page.getByTestId('model-light').click()
  await expect(viewer).toHaveAttribute('data-light', 'lookdev')
  const camera = await page.getByTestId('model-viewer-orbit').innerText()
  const before = await settled(stage)
  expect(surfaceOf(before).coverage, 'the model is on screen before the reset').toBeGreaterThan(0.02)
  const downloads = watchModelDownloads(page)
  const released = await contextReleases(page)

  // The device goes away: the view says so rather than sitting blank.
  await loseGraphics(stage)
  await expect(viewer).toHaveAttribute('data-graphics', 'lost')
  await expect(page.getByTestId('graphics-reset')).toContainText('The graphics device was reset. Restoring the view…')

  // And comes back: the same model, from the same camera, under the same light,
  // from what the view already held rather than from the server.
  await restoreGraphics(page)
  await expect(viewer).toHaveAttribute('data-graphics', 'live')
  await expect(page.getByTestId('graphics-reset')).toBeEmpty()
  await expect(page.getByTestId('model-viewer-orbit')).toHaveText(camera)
  await expect(viewer).toHaveAttribute('data-light', 'lookdev')
  expectSamePicture(await settled(stage), before, 'after the device came back')
  expect(await contextReleases(page), 'recovering released no context of its own').toBe(released + 1)
  await page.screenshot({ path: testInfo.outputPath('model-restored.png'), fullPage: true })

  // A device that never comes back: after a short wait the view offers to
  // reopen, and reopening draws the same picture on a new surface.
  await loseGraphics(stage)
  await expect(viewer).toHaveAttribute('data-graphics', 'lost')
  const reopen = page.getByRole('button', { name: 'Reopen view' })
  await expect(reopen).toBeVisible()
  await expect(viewer).toHaveAttribute('data-graphics', 'stalled')
  await expect(page.getByTestId('graphics-reset')).toContainText('did not come back')
  await page.screenshot({ path: testInfo.outputPath('model-stalled.png'), fullPage: true })
  await reopen.click()
  await expect(viewer).toHaveAttribute('data-graphics', 'live')
  await expect(page.getByTestId('graphics-reset')).toBeEmpty()
  await expect(page.locator('.model-stage canvas')).toHaveCount(1)
  await expect(page.getByTestId('model-viewer-orbit')).toHaveText(camera)
  expectSamePicture(await settled(stage), before, 'after reopening')

  // The new surface is the live one: turning the camera draws a new picture.
  await stage.focus()
  await stage.press('ArrowLeft')
  await expect(page.getByTestId('model-viewer-orbit')).not.toHaveText(camera)
  expect((await settled(stage)).equals(before), 'the reopened view draws when the camera turns').toBe(false)
  expect(downloads, 'the model was not fetched again').toEqual([])
  expect(await contextReleases(page), 'reopening released no context of its own').toBe(released + 2)

  // Closing the view still lets its context go, once.
  await page.getByRole('button', { name: 'Asset library' }).click()
  await expect(page.locator('canvas')).toHaveCount(0)
  await expect.poll(() => contextReleases(page)).toBe(released + 3)
  verifyConsole()
})

test('a scene view draws the same scene again after the graphics device is reset, keeping camera and selection', async ({ page }, testInfo) => {
  test.setTimeout(90_000)
  const verifyConsole = failOnConsoleErrors(page)
  const label = testInfo.project.name
  const name = `graphics-reset-scene-${label}`
  await countContextReleases(page)
  await importOwnBlock(page, name)

  await page.getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByTestId('scene-workspace')).toBeVisible()
  await page.getByRole('button', { name: 'New scene' }).click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 1')
  const objects = page.getByTestId('scene-objects')
  await objects.getByLabel('Add model to scene').selectOption({ label: name })
  const placedBlock = objects.getByRole('button', { name: new RegExp(name) })
  await expect(placedBlock).toHaveAttribute('aria-pressed', 'true')
  const viewport = page.getByTestId('scene-viewport')
  const stage = page.getByTestId('scene-stage')
  await expect(viewport).toHaveAttribute('data-state', 'ready')
  await expect(stage).toHaveAttribute('data-objects', '1')
  // The selected object's handles are on screen, where the camera puts them.
  await expect(stage).toHaveAttribute('data-handle', /^\[/)

  // The artist's own working camera, not yet saved.
  await stage.focus()
  await stage.press('ArrowRight')
  await stage.press('ArrowUp')
  const before = await settled(stage)
  const handle = await stage.getAttribute('data-handle')
  expect(surfaceOf(before).coverage, 'the scene is on screen before the reset').toBeGreaterThan(0.01)
  const downloads = watchModelDownloads(page)
  const released = await contextReleases(page)

  await loseGraphics(stage)
  await expect(viewport).toHaveAttribute('data-graphics', 'lost')
  await expect(page.getByTestId('graphics-reset')).toContainText('The graphics device was reset. Restoring the view…')

  await restoreGraphics(page)
  await expect(viewport).toHaveAttribute('data-graphics', 'live')
  await expect(page.getByTestId('graphics-reset')).toBeEmpty()
  await expect(placedBlock).toHaveAttribute('aria-pressed', 'true')
  await expect(stage).toHaveAttribute('data-objects', '1')
  await expect(stage).toHaveAttribute('data-handle', handle!)
  expectSamePicture(await settled(stage), before, 'after the device came back')
  expect(await contextReleases(page), 'recovering released no context of its own').toBe(released + 1)
  await page.screenshot({ path: testInfo.outputPath('scene-restored.png'), fullPage: true })

  await loseGraphics(stage)
  const reopen = page.getByRole('button', { name: 'Reopen view' })
  await expect(reopen).toBeVisible()
  await expect(viewport).toHaveAttribute('data-graphics', 'stalled')
  await page.screenshot({ path: testInfo.outputPath('scene-stalled.png'), fullPage: true })
  await reopen.click()
  await expect(viewport).toHaveAttribute('data-graphics', 'live')
  await expect(page.locator('.scene-stage canvas')).toHaveCount(1)
  await expect(placedBlock).toHaveAttribute('aria-pressed', 'true')
  await expect(stage).toHaveAttribute('data-handle', handle!)
  expectSamePicture(await settled(stage), before, 'after reopening')

  // The handles moved to the new surface: dragging the selected object's
  // handle there moves the object, into working state, as it did before.
  const placement = page.getByTestId('scene-placement')
  const placed = async () => Promise.all(['position X', 'position Y', 'position Z'].map(field => placement.getByLabel(field).inputValue()))
  const resting = await placed()
  const [x, y] = JSON.parse(handle!) as [number, number]
  const box = (await stage.boundingBox())!
  await page.mouse.move(box.x + x, box.y + y)
  await page.mouse.down()
  for (let step = 1; step <= 8; step += 1) await page.mouse.move(box.x + x + 60 * step / 8, box.y + y)
  await page.mouse.up()
  await expect.poll(placed, { message: 'the handle on the reopened surface moves the object' }).not.toEqual(resting)

  // And a click on empty floor clears the selection, which only the live
  // canvas can tell.
  if (label === 'tablet') await page.touchscreen.tap(box.x + 24, box.y + 24)
  else await page.mouse.click(box.x + 24, box.y + 24)
  await expect(placedBlock).toHaveAttribute('aria-pressed', 'false')
  expect(downloads, 'the model was not fetched again').toEqual([])
  expect(await contextReleases(page), 'reopening released no context of its own').toBe(released + 2)

  // The working scene saves as usual, and closing the view still lets its
  // context go, once.
  await page.getByTestId('scene-save').click()
  await expect(page.getByTestId('scene-version')).toContainText('Version 2')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Asset library' })).toBeVisible()
  await expect(page.locator('canvas')).toHaveCount(0)
  await expect.poll(() => contextReleases(page)).toBe(released + 3)
  verifyConsole()
})
