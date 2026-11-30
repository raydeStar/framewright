import { expect, test, type Locator, type Page } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

/**
 * Reviewing a library that keeps receiving revisions: the model that was just
 * given one comes first, every revision says when it was made in the
 * reviewer's own time, quick review can be kept to models, and a model's
 * reference image is looked at over the model and closed back to it.
 */

const block = fileURLToPath(new URL('../../../fixtures/glb/asymmetric-block.glb', import.meta.url))
const post = fileURLToPath(new URL('../../../fixtures/glb/asymmetric-post.glb', import.meta.url))
const pixel = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII='

// A zone half an hour off every whole-hour zone, and neither UTC nor this
// workstation's: a date drawn in any other zone reads differently here.
const ZONE = 'Asia/Kolkata'
test.use({ timezoneId: ZONE, locale: 'en-US' })

function png(label: string) { return Buffer.concat([Buffer.from(pixel, 'base64'), Buffer.from(label)]) }

/** A per-run copy of a GLB fixture, so each journey owns its own model. */
function ownModel(source: string, label: string) {
  const bytes = readFileSync(source)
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
  return Buffer.concat([header, json, binary])
}

const glb = (name: string, source: string) => ({ name: `${name}.glb`, mimeType: 'model/gltf-binary', buffer: ownModel(source, name) })

function failOnConsoleErrors(page: Page) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  // Leaving a model aborts a GLB still in flight; WebKit reports the abort.
  const allowed = [/due to access control checks/, /TypeError: Load failed/]
  return () => {
    const unexpected = errors.filter(message => !allowed.some(pattern => pattern.test(message)))
    expect(unexpected, `Browser errors: ${unexpected.join('\n')}`).toEqual([])
  }
}

async function openLibrary(page: Page) {
  // A new model renders its library thumbnail, which headless WebKit cannot
  // do faithfully; that is a thumbnail matter, not this journey's.
  await page.route('**/api/assets/*/poster', route =>
    route.request().method() === 'PUT' ? route.fulfill({ status: 204 }) : route.fallback())
  await page.goto('/')
  await page.getByRole('button', { name: 'Assets', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Asset library' })).toBeVisible()
}

async function importInto(page: Page, files: { name: string; mimeType: string; buffer: Buffer }[]) {
  await page.locator('.asset-hero input[type="file"]').setInputFiles(files)
  await expect(page.getByText(new RegExp(`${files.length} assets? imported into the library`))).toBeVisible()
}

interface StoredAsset { id: string; kind: string; displayName: string; createdAt: string; revisionNumber?: number; revisionFamilyId?: string; isCurrentRevision: boolean; isArchived: boolean; reviewDecision: string; contentUrl: string }
async function stored(page: Page): Promise<StoredAsset[]> {
  return (await page.request.get('/api/assets?includeArchived=true')).json()
}

/** The date as the reviewer reads it, worked out here rather than by the app. */
const local = (iso: string) => new Intl.DateTimeFormat('en-US', { timeZone: ZONE, month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' }).format(new Date(iso))
const plain = (text: string) => text.replace(/\s/g, ' ').trim()

async function expectTime(time: Locator, iso: string, prefix = '') {
  await expect(time).toHaveAttribute('datetime', iso)
  expect(plain(await time.innerText())).toBe(plain(`${prefix}${local(iso)}`))
  expect(await time.innerText()).not.toMatch(/\d{4}-\d{2}-\d{2}T/)
}

/** A revision added from the model page has landed: it is selected and the page is no longer busy. */
async function addedRevision(revisions: Locator) {
  await expect(revisions.getByRole('button', { name: /^v2/ })).toHaveAttribute('aria-pressed', 'true')
  await expect(revisions.getByRole('button', { name: 'Add revision' })).toBeEnabled()
}

const cardNames = (page: Page) => page.locator('.asset-card .asset-card-copy strong').allInnerTexts()

test('the model given the newest revision comes first, and every revision says when it was made', async ({ page }, testInfo) => {
  test.setTimeout(120_000)
  const verifyConsole = failOnConsoleErrors(page)
  const label = `${testInfo.project.name}-${Date.now()}`
  const older = `newest-older-${label}`
  const newer = `newest-newer-${label}`
  await openLibrary(page)
  await importInto(page, [glb(older, block)])
  await importInto(page, [glb(newer, post)])
  await page.getByRole('button', { name: /^Models/ }).click()
  await expect(page.getByLabel('Sort assets')).toHaveValue('newest')
  await expect.poll(async () => (await cardNames(page)).slice(0, 2)).toEqual([newer, older])

  // The older model is given a revision, and then its first revision is made
  // current again, so the card still shows v1 while its newest work is v2.
  await page.getByRole('button', { name: `Open ${older}` }).click()
  const revisions = page.getByTestId('model-revisions')
  await expect(page.getByTestId('model-viewer')).toHaveAttribute('data-state', 'ready')
  await revisions.locator('input[type="file"]').setInputFiles(glb(`${older}-v2`, post))
  await addedRevision(revisions)
  await revisions.getByRole('button', { name: /^v1/ }).click()
  await revisions.getByRole('button', { name: 'Make current' }).click()
  await expect(revisions.getByRole('button', { name: /^v1 Current/ })).toBeVisible()

  // Each revision in the switcher says when it was made, in the reviewer's zone.
  const family = (await stored(page)).filter(item => item.displayName === older && item.kind === 'Model')
  const v1 = family.find(item => item.revisionNumber === 1)!
  const v2 = family.find(item => item.revisionNumber === 2)!
  expect(v1.isCurrentRevision && !v2.isCurrentRevision, 'v1 is current, v2 is the newest').toBe(true)
  await expectTime(revisions.getByRole('button', { name: /^v1/ }).locator('time'), v1.createdAt)
  await expectTime(revisions.getByRole('button', { name: /^v2/ }).locator('time'), v2.createdAt)

  // Back in the library the older model now leads: its newest revision is the
  // newest thing in the library, though the revision it shows is not.
  await page.getByRole('button', { name: 'Asset library' }).click()
  await expect.poll(async () => (await cardNames(page)).slice(0, 2)).toEqual([older, newer])
  const card = page.locator('.asset-card').filter({ has: page.getByRole('button', { name: `Open ${older}` }) })
  await expectTime(card.locator('time.asset-card-date'), v2.createdAt, 'v2 · ')
  const newerCard = page.locator('.asset-card').filter({ has: page.getByRole('button', { name: `Open ${newer}` }) })
  const newerAsset = (await stored(page)).find(item => item.displayName === newer && item.kind === 'Model')!
  await expectTime(newerCard.locator('time.asset-card-date'), newerAsset.createdAt)

  // A refresh keeps the order: it is the library's, not a moment's.
  await page.reload()
  await expect.poll(async () => (await cardNames(page)).slice(0, 2)).toEqual([older, newer])
  // Name order is untouched: "newest-newer" before "newest-older", whatever was revised.
  await page.getByLabel('Sort assets').selectOption('name')
  const byName = await cardNames(page)
  expect(byName.indexOf(newer)).toBeGreaterThanOrEqual(0)
  expect(byName.indexOf(newer)).toBeLessThan(byName.indexOf(older))
  verifyConsole()
})

test('quick review from the Models view reviews models only, and can widen to every kind', async ({ page }, testInfo) => {
  test.setTimeout(120_000)
  const verifyConsole = failOnConsoleErrors(page)
  // "!" sorts these ahead of every other name, so they open the walk.
  const label = `!kind-walk-${testInfo.project.name}-${Date.now()}`
  const model = `${label} a-model`
  const image = `${label} b-image`
  await openLibrary(page)
  await importInto(page, [glb(model, block), { name: `${image}.png`, mimeType: 'image/png', buffer: png(image) }])
  await page.getByRole('button', { name: /^Models/ }).click()

  const pending = (kind?: string) => stored(page).then(items => items.filter(item =>
    (!item.revisionFamilyId || item.isCurrentRevision) && !item.isArchived && item.reviewDecision === 'Pending' && (!kind || item.kind === kind)).length)
  await expect(page.getByTestId('quick-review-open')).toContainText(`${await pending('Model')} pending`)
  await page.getByTestId('quick-review-open').click()

  const review = page.getByTestId('quick-review')
  const shown = page.getByTestId('quick-review-name')
  const facts = page.getByTestId('quick-review-revision')
  await expect(review).toBeVisible()
  await expect(page).toHaveURL(/\/assets\/models\/review$/)
  await expect(page.getByTestId('quick-review-kind-Model')).toHaveAttribute('aria-pressed', 'true')
  await expect(review.locator('.eyebrow').first()).toHaveText('Quick review · models only')
  await expect(page.getByTestId('quick-review-kind-Model')).toContainText(String(await pending('Model')))
  await expect(page.getByTestId('quick-review-kind-all')).toContainText(String(await pending()))
  await expect(page.getByTestId('quick-review-progress')).toContainText(`of ${await pending('Model')} pending models`)
  await expect(shown).toHaveText(model)
  await expect(facts).toContainText('· Model ·')
  // The image that sorts right after it is not in a models-only walk.
  if (await page.getByTestId('quick-review-next').isEnabled()) {
    await page.getByTestId('quick-review-next').click()
    await expect(shown).not.toHaveText(model)
    await expect(shown).not.toHaveText(image)
    await expect(facts).toContainText('· Model ·')
    await page.getByTestId('quick-review-prev').click()
    await expect(shown).toHaveText(model)
  }

  // Every kind: the model on screen stays on screen, and the image follows it.
  await page.getByTestId('quick-review-kind-all').click()
  await expect(page).toHaveURL(/\/assets\/review$/)
  await expect(page.getByTestId('quick-review-kind-all')).toHaveAttribute('aria-pressed', 'true')
  await expect(shown).toHaveText(model)
  await page.keyboard.press('ArrowRight')
  await expect(shown).toHaveText(image)
  await expect(facts).toContainText('· Image ·')
  const imageAsset = (await stored(page)).find(item => item.kind === 'Image' && item.displayName.startsWith(image))!
  await expectTime(review.locator('.quick-review-made time'), imageAsset.createdAt)

  // Back to models: the image is not one, so the walk opens on the first model waiting.
  await page.getByTestId('quick-review-kind-Model').click()
  await expect(page).toHaveURL(/\/assets\/models\/review$/)
  await expect(shown).toHaveText(model)
  // A refresh comes back to a models-only review.
  await page.reload()
  await expect(page.getByTestId('quick-review-kind-Model')).toHaveAttribute('aria-pressed', 'true')
  await expect(shown).toHaveText(model)

  // Approving moves on to the next model, never to the image between. (The
  // button, not the A key: WebKit gives a freshly reloaded page no keyboard.)
  await page.getByTestId('quick-review-approve').click()
  await expect(page.getByTestId('quick-review-status')).toContainText(`Approved ${model}`)
  await expect(shown).not.toHaveText(image)
  const after = await stored(page)
  expect(after.find(item => item.displayName === model)?.reviewDecision).toBe('Approved')
  expect(after.find(item => item.displayName === image)?.reviewDecision).toBe('Pending')

  // Leaving lands on the view of what was reviewed.
  await review.getByRole('button', { name: 'Asset library' }).click()
  await expect(page).toHaveURL(/\/assets\/models$/)
  verifyConsole()
})

test('a reference image opens over its model and closes back to the same revision and camera', async ({ page }, testInfo) => {
  test.setTimeout(120_000)
  const verifyConsole = failOnConsoleErrors(page)
  const name = `reference-over-${testInfo.project.name}-${Date.now()}`
  await openLibrary(page)
  // The image has the model's name, so the model offers to link it.
  const picture = png(name)
  await importInto(page, [glb(name, block), { name: `${name}.png`, mimeType: 'image/png', buffer: picture }])
  const uploaded = (await stored(page)).find(asset => asset.kind === 'Image' && asset.displayName === name)
  expect(uploaded).toBeDefined()
  expect(await (await page.request.get(uploaded!.contentUrl)).body()).toEqual(picture)
  await page.getByRole('button', { name: /^Models/ }).click()
  await page.getByRole('button', { name: `Open ${name}` }).click()
  const workspace = page.getByTestId('model-workspace')
  const viewer = page.getByTestId('model-viewer')
  const stage = page.getByTestId('model-stage')
  const orbit = page.getByTestId('model-viewer-orbit')
  const revisions = page.getByTestId('model-revisions')
  await expect(viewer).toHaveAttribute('data-state', 'ready')
  await page.getByTestId('reference-link-exact').click()
  await expect(page.getByTestId('reference-open')).toBeVisible()

  // Look at an earlier revision, from a turned camera.
  await revisions.locator('input[type="file"]').setInputFiles(glb(`${name}-v2`, post))
  await addedRevision(revisions)
  await revisions.getByRole('button', { name: /^v1/ }).click()
  await expect(revisions.getByRole('button', { name: /^v1/ })).toHaveAttribute('aria-pressed', 'true')
  await expect(viewer).toHaveAttribute('data-state', 'ready')
  await expect(stage).toHaveAttribute('data-loaded-max', '2,1,0.75')
  await stage.focus()
  for (let step = 0; step < 4; step++) await stage.press('ArrowRight')
  await stage.press('ArrowUp')
  await expect(orbit).toContainText('yaw 1.22')
  const camera = await orbit.innerText()
  const address = page.url()
  await stage.locator('canvas').evaluate(canvas => { canvas.dataset.sameSurface = 'yes' })

  // The thumbnail lays the image over the model; nothing underneath moves.
  const image = (await stored(page)).find(item => item.kind === 'Image' && item.displayName.startsWith(name))!
  await page.getByTestId('reference-open').click()
  const overlay = page.getByTestId('reference-overlay')
  await expect(overlay).toBeVisible()
  await expect(overlay.getByRole('img', { name: image.displayName })).toHaveAttribute('src', image.contentUrl)
  await expect(page.getByRole('dialog')).toHaveAccessibleName(image.displayName)
  expect(page.url()).toBe(address)
  // The arrows belong to the open image, not to stepping through the library.
  await page.keyboard.press('ArrowRight')
  expect(page.url()).toBe(address)

  // The X in the corner closes it, back on the same revision and camera.
  const close = page.getByTestId('reference-overlay-close')
  await expect(close).toHaveAccessibleName('Close the reference image and return to the model')
  const box = (await close.boundingBox())!, panel = (await overlay.boundingBox())!
  expect(box.x + box.width).toBeGreaterThan(panel.x + panel.width - 24)
  expect(box.y).toBeLessThan(panel.y + 24)
  await close.click()
  await expect(overlay).toHaveCount(0)
  await expect(workspace).toBeVisible()
  await expect(revisions.getByRole('button', { name: /^v1/ })).toHaveAttribute('aria-pressed', 'true')
  await expect(orbit).toHaveText(camera)
  await expect(stage.locator('canvas')).toHaveAttribute('data-same-surface', 'yes')
  expect(page.url()).toBe(address)

  // Escape closes it the same way.
  await page.getByTestId('reference-open').click()
  await expect(overlay).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(overlay).toHaveCount(0)
  await expect(orbit).toHaveText(camera)

  // The image's own page is still one step away, and back returns to the model.
  await page.getByTestId('reference-open').click()
  await overlay.getByTestId('reference-overlay-page').click()
  await expect(page.locator('.image-revision-workspace')).toBeVisible()
  await expect(page).toHaveURL(new RegExp(`/assets/models/${image.id}$`))
  await page.locator('.image-revision-header').getByRole('button', { name: 'Assets', exact: true }).click()
  await expect(workspace).toBeVisible()
  await expect(viewer).toHaveAttribute('data-state', 'ready')
  verifyConsole()
})
