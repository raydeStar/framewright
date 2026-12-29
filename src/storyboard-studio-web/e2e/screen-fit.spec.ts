import { expect, test, type Locator, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

/**
 * Things an artist reads or presses must not sit under something else, run into
 * each other, or fade into the background. Each check here was once a real
 * screen where they did.
 */

const block = fileURLToPath(new URL('../../../fixtures/glb/asymmetric-block.glb', import.meta.url))
const headers = { 'X-Storyboard-Studio': '1' }

/** A per-run copy of a GLB fixture, so each journey owns its own model. */
function ownModel(label: string) {
  const bytes = readFileSync(block)
  const jsonLength = bytes.readUInt32LE(12)
  const document = JSON.parse(bytes.subarray(20, 20 + jsonLength).toString('utf8'))
  document.scenes[0].name = `${document.scenes[0].name} ${label}`
  let json = Buffer.from(JSON.stringify(document), 'utf8')
  if (json.length % 4 !== 0) json = Buffer.concat([json, Buffer.alloc(4 - (json.length % 4), 0x20)])
  const binary = bytes.subarray(20 + jsonLength)
  const header = Buffer.alloc(20)
  header.writeUInt32LE(0x46546c67, 0); header.writeUInt32LE(2, 4)
  header.writeUInt32LE(12 + 8 + json.length + binary.length, 8)
  header.writeUInt32LE(json.length, 12); header.writeUInt32LE(0x4e4f534a, 16)
  return { name: `${label}.glb`, mimeType: 'model/gltf-binary', buffer: Buffer.concat([header, json, binary]) }
}

async function expectApart(one: Locator, other: Locator, what: string) {
  const a = (await one.boundingBox())!, b = (await other.boundingBox())!
  const across = Math.min(a.x + a.width, b.x + b.width) - Math.max(a.x, b.x)
  const down = Math.min(a.y + a.height, b.y + b.height) - Math.max(a.y, b.y)
  expect(across > 0.5 && down > 0.5, what).toBe(false)
}

/** WCAG contrast of an element's text against the first solid colour behind it. */
async function contrastOn(page: Page, text: string, behind: string) {
  return page.evaluate(([textSelector, behindSelector]) => {
    const light = (selector: string, property: 'color' | 'backgroundColor') => {
      const [r, g, b] = getComputedStyle(document.querySelector(selector)!)[property].match(/[\d.]+/g)!.map(Number)
        .map(value => value / 255).map(value => value <= .04045 ? value / 12.92 : ((value + .055) / 1.055) ** 2.4)
      return .2126 * r + .7152 * g + .0722 * b
    }
    const [high, low] = [light(textSelector, 'color'), light(behindSelector, 'backgroundColor')].sort((a, b) => b - a)
    return (high + .05) / (low + .05)
  }, [text, behind])
}

test('a sound clip keeps its name on one line, clear of its waveform', async ({ page }) => {
  const label = 'A very long line of dialogue that no clip this short could ever hold'
  const clip = await (await page.request.post('/api/timeline/clips', { headers, data: {
    track: 'Dialogue', label, startFrame: 0, durationFrames: 48, trimStartSeconds: 0, volume: 1, assetId: null, voiceProfileId: null, text: label,
  } })).json() as { id: string }
  try {
    await page.goto('/')
    await page.getByRole('navigation', { name: 'Production workspaces' }).getByRole('button', { name: 'Sequence', exact: true }).click()
    const button = page.getByRole('button', { name: `Edit dialogue clip ${label}` })
    const name = button.getByText(label, { exact: true })
    await expect(name).toBeVisible()
    const fit = await button.evaluate(node => {
      const title = node.querySelector('b')!, wave = node.querySelector('.wave')!, words = node.querySelector('span')!.getBoundingClientRect()
      return {
        lines: Math.round(title.getBoundingClientRect().height / parseFloat(getComputedStyle(title).lineHeight)),
        inside: title.getBoundingClientRect().right <= node.getBoundingClientRect().right,
        // Beside the words, or so faint behind them that they still read.
        clear: wave.getBoundingClientRect().top >= words.bottom - 1 || Number(getComputedStyle(wave).opacity) <= .2,
      }
    })
    expect(fit).toEqual({ lines: 1, inside: true, clear: true })
  } finally {
    await page.request.delete(`/api/timeline/clips/${clip.id}`, { headers })
  }
})

test('the blank sketch page can be read, and search speaks the board’s words', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('button', { name: /Open SH-010,/ }).click()
  await page.getByRole('button', { name: /^Sketch/ }).last().click()
  await expect(page.getByTestId('sketch-workspace')).toBeVisible()
  const hint = page.locator('.sketch-empty')
  if (await hint.count()) {
    expect(await contrastOn(page, '.sketch-empty strong', '.sketch-stage')).toBeGreaterThanOrEqual(4.5)
    expect(await contrastOn(page, '.sketch-empty', '.sketch-stage')).toBeGreaterThanOrEqual(4.5)
  }
  expect(await contrastOn(page, '.sketch-stage-meta', '.sketch-stage')).toBeGreaterThanOrEqual(4.5)

  await page.keyboard.press('Control+k')
  const search = page.getByTestId('command-palette')
  await expect(search.getByRole('option', { name: /SH-010/ })).toBeVisible()
  await expect(search.getByText(/Ratified|NeedsWork/)).toHaveCount(0)
  const code = search.locator('.command-code').first()
  expect(await code.evaluate(node => node.scrollWidth - node.clientWidth)).toBeLessThanOrEqual(1)
  expect(await code.evaluate(node => node.getClientRects().length && getComputedStyle(node).whiteSpace)).toBe('nowrap')
})

test('nothing covers the buttons on the model page or in Quick review', async ({ page }, testInfo) => {
  const label = `fit-${testInfo.project.name}-${Date.now()}`
  // A new model renders its library thumbnail, which headless WebKit cannot do.
  await page.route('**/api/assets/*/poster', route => route.request().method() === 'PUT' ? route.fulfill({ status: 204 }) : route.fallback())
  // A library job that failed leaves its notice on the screen until dismissed.
  await page.route('**/api/studio', async route => {
    const response = await route.fetch()
    const studio = await response.json()
    studio.jobs = [{
      id: '00000000-0000-0000-0000-0000000000aa', shotId: '', shotCode: 'LIBRARY', kind: 'Image to 3D', state: 'Failed', progress: 40,
      phase: 'Failed', backend: 'fixture', createdAt: new Date().toISOString(), attempt: 1, workType: 'Asset',
      error: 'The renderer stopped answering before the model was finished, so nothing was added to the library.',
    }]
    await route.fulfill({ response, json: studio })
  })
  await page.goto('/')
  await page.getByRole('navigation', { name: 'Production workspaces' }).getByRole('button', { name: 'Assets', exact: true }).click()
  await page.locator('.asset-hero input[type="file"]').setInputFiles([ownModel(`${label}-a`), ownModel(`${label}-b`)])
  await expect(page.getByText('2 assets imported into the library.')).toBeVisible()

  await page.getByRole('button', { name: `Open ${label}-a` }).click()
  const model = page.getByTestId('model-workspace')
  const director = model.getByRole('button', { name: 'Director Mode', exact: true })
  await expect(director).toBeInViewport({ ratio: 1 })
  await expectApart(model.getByTestId('asset-step-next'), director, 'Next sits under Director Mode')
  await expectApart(model.getByTestId('asset-step-previous'), model.getByRole('heading', { level: 1 }), 'Previous sits over the model name')
  await model.getByRole('button', { name: 'Asset library' }).click()

  await page.getByRole('button', { name: 'Quick review' }).click()
  const review = page.getByTestId('quick-review')
  const notice = page.getByTestId('jobs-dock-stalled')
  await expect(notice).toBeInViewport({ ratio: 1 })
  for (const name of [/^Previous/, /^Send back/, /^Approve/, /^Next/, /^Undo/]) {
    await expectApart(notice, review.locator('.quick-review-actions').getByRole('button', { name }), `The failed job covers ${name}`)
  }
  for (const name of ['Retry', 'Refresh', 'Dismiss job failure']) await expect(notice.getByRole('button', { name, exact: true })).toBeInViewport({ ratio: 1 })
  await expectApart(notice.getByRole('button', { name: 'Retry' }), notice.getByRole('button', { name: 'Refresh' }), 'Retry and Refresh overlap')
  await notice.getByRole('button', { name: 'Dismiss job failure' }).click()
  await expect(notice).toHaveCount(0)
})

test('a tablet on its side still shows the whole shot and sketch pages', async ({ page }) => {
  await page.setViewportSize({ width: 1194, height: 834 })
  await page.goto('/')
  await page.getByRole('button', { name: /Open SH-010,/ }).click()
  const shot = page.getByTestId('shot-workspace')
  await expect(shot.locator('.review-bar')).toBeInViewport({ ratio: 1 })
  const title = shot.locator('.canvas-title')
  await expectApart(title, shot.locator('.canvas-toolbar .segmented'), 'The shot title sits under the tools')
  await expectApart(title, shot.locator('.canvas-toolbar .toolbar-actions'), 'The shot title sits under the actions')

  await page.getByRole('button', { name: /^Sketch/ }).last().click()
  const panel = page.locator('.sketch-inspector')
  await expectApart(panel.locator('> header > span'), panel.getByText('Creative brief', { exact: true }), 'The panel heading runs into the brief')
})

test('the scene page shows its lists only once they will stay put, so a tap lands on the object it was aimed at', async ({ page, request }) => {
  const scenes = await (await request.get('/api/scenes')).json() as unknown[]
  if (scenes.length === 0) expect((await request.post('/api/scenes', { headers, data: { name: 'Slow stage' } })).ok()).toBeTruthy()

  // The 3D view arrives in its own file. Hold it back, the way a slow tablet does.
  let release = () => {}
  const held = new Promise<void>(resolve => { release = resolve })
  await page.route(/SceneViewport[^/]*\.js/, async route => { await held; await route.continue() })
  // Note where the object list is from the first frame it is on the page.
  await page.addInitScript(() => {
    const seen: number[] = (window as unknown as { listTops: number[] }).listTops = []
    const look = () => {
      const list = document.querySelector('[data-testid="scene-objects"]')
      if (list) seen.push(Math.round(list.getBoundingClientRect().top))
      requestAnimationFrame(look)
    }
    requestAnimationFrame(look)
  })
  await page.goto('/')
  await page.getByRole('navigation', { name: 'Production workspaces' }).getByRole('button', { name: 'Scene', exact: true }).click()
  await expect(page.getByText('Opening the scene view…')).toBeVisible()
  await page.waitForTimeout(300)
  release()
  await expect(page.getByRole('button', { name: 'Frame all' })).toBeVisible()
  await expect(page.getByTestId('scene-objects')).toBeVisible()
  await page.waitForTimeout(700)
  const tops = await page.evaluate(() => (window as unknown as { listTops: number[] }).listTops)
  expect(tops.length).toBeGreaterThan(1)
  expect(Math.max(...tops) - Math.min(...tops), 'The object list moved after it appeared').toBeLessThanOrEqual(2)
})
