import { expect, test, type Page } from '@playwright/test'

// Back and Forward step between workspaces, shots and references, the way they
// step between pages anywhere else, instead of leaving the studio. Changes
// inside one place, such as the library's view, refine its address without a
// step of their own.

const rail = (page: Page) => page.getByRole('navigation', { name: 'Production workspaces' })
const railButton = (page: Page, label: string) => rail(page).getByRole('button', { name: label, exact: true })
const expectWorkspace = (page: Page, label: string) => expect(railButton(page, label)).toHaveAttribute('aria-current', 'page')
const libraryView = (page: Page, label: RegExp) => page.getByRole('complementary', { name: 'Asset collections' }).getByRole('button', { name: label })
const pathOf = (page: Page) => new URL(page.url()).pathname

async function shots(page: Page) {
  return await (await page.request.get('/api/studio')).json() as { shots: { id: string; code: string }[] }
}

test('Back and Forward step between workspaces instead of leaving the studio', async ({ page }) => {
  await page.goto('/')
  await expectWorkspace(page, 'Board')

  await railButton(page, 'Assets').click()
  await expectWorkspace(page, 'Assets')
  await expect.poll(() => pathOf(page)).toBe('/assets')
  // Choosing a view inside the library describes the same place more closely,
  // so it changes the address without becoming a step of its own.
  await libraryView(page, /^Images/).click()
  await expect(libraryView(page, /^Images/)).toHaveClass(/active/)
  await expect.poll(() => pathOf(page)).toBe('/assets/images')

  await railButton(page, 'Scene').click()
  await expectWorkspace(page, 'Scene')
  await expect(page.getByTestId('scene-workspace')).toBeVisible()
  await expect.poll(() => pathOf(page)).toBe('/scene')

  await page.goBack()
  await expectWorkspace(page, 'Assets')
  await expect.poll(() => pathOf(page)).toBe('/assets/images')
  await expect(libraryView(page, /^Images/)).toHaveClass(/active/)

  await page.goBack()
  await expectWorkspace(page, 'Board')
  await expect(page.getByTestId('board-workspace')).toBeVisible()
  await expect.poll(() => pathOf(page)).toBe('/')

  await page.goForward()
  await expectWorkspace(page, 'Assets')
  await expect(libraryView(page, /^Images/)).toHaveClass(/active/)
  await page.goForward()
  await expectWorkspace(page, 'Scene')
  await expect(page.getByTestId('scene-workspace')).toBeVisible()
  await expect.poll(() => pathOf(page)).toBe('/scene')
})

test('Back returns to the shot that was open', async ({ page }) => {
  const studio = await shots(page)
  expect(studio.shots.length).toBeGreaterThanOrEqual(2)
  const [first, second] = studio.shots
  const shotCode = page.locator('.context-center')

  await page.goto('/')
  await page.getByRole('button', { name: new RegExp(`^Open ${first.code},`) }).click()
  await expectWorkspace(page, 'Shot')
  await expect(shotCode).toContainText(first.code)
  await expect.poll(() => pathOf(page)).toBe(`/shot/${first.id}`)

  await page.goBack()
  await expectWorkspace(page, 'Board')
  await page.getByRole('button', { name: new RegExp(`^Open ${second.code},`) }).click()
  await expectWorkspace(page, 'Shot')
  await expect(shotCode).toContainText(second.code)
  await expect.poll(() => pathOf(page)).toBe(`/shot/${second.id}`)

  // From one shot to the next through the command palette, then back.
  await page.keyboard.press('Control+k')
  await page.getByRole('option', { name: new RegExp(`^${first.code}`) }).click()
  await expect(shotCode).toContainText(first.code)
  await expect.poll(() => pathOf(page)).toBe(`/shot/${first.id}`)
  await page.goBack()
  await expectWorkspace(page, 'Shot')
  await expect(shotCode).toContainText(second.code)
  await expect.poll(() => pathOf(page)).toBe(`/shot/${second.id}`)
})

test('a reference opened from the board is a place Back returns from', async ({ page }, testInfo) => {
  const name = `History token ${testInfo.project.name} ${Date.now()}`
  const created = await page.request.post('/api/references', { data: { name, category: 'Prop', description: 'A square token for the history journey.', lockedConstraint: 'The token stays square.', accent: '#7a8e9c' } })
  expect(created.ok()).toBe(true)
  const reference = await created.json() as { id: string }
  const context = page.locator('.context-center')

  await page.goto('/')
  await page.getByRole('tab', { name: /References/ }).click()
  await page.getByRole('button', { name: new RegExp(`^Open ${name},`) }).click()
  await expect(context).toContainText(name)
  await expect(context).toContainText('Reference')
  await expect.poll(() => pathOf(page)).toBe(`/authority/${reference.id}`)

  await page.goBack()
  await expectWorkspace(page, 'Board')
  await expect(page.getByRole('button', { name: new RegExp(`^Open ${name},`) })).toBeVisible()
  await page.goForward()
  await expect(context).toContainText(name)
  await page.reload()
  await expect(context).toContainText(name)
  await expect(context).toContainText('Reference')
})

test('a deep link opens its workspace, and a reload keeps the place', async ({ page }) => {
  const studio = await shots(page)
  await page.goto('/scene')
  await expectWorkspace(page, 'Scene')
  await expect(page.getByTestId('scene-workspace')).toBeVisible()

  await page.goto('/assets/images')
  await expectWorkspace(page, 'Assets')
  await expect(libraryView(page, /^Images/)).toHaveClass(/active/)

  await page.goto(`/shot/${studio.shots[0].id}`)
  await expectWorkspace(page, 'Shot')
  await expect(page.locator('.context-center')).toContainText(studio.shots[0].code)

  await page.goto('/')
  await railButton(page, 'Sounds').click()
  await expectWorkspace(page, 'Sounds')
  await page.reload()
  await expectWorkspace(page, 'Sounds')
  await expect.poll(() => pathOf(page)).toBe('/sounds')
  // The step to Sounds survives the reload: Back still returns to the board.
  await page.goBack()
  await expectWorkspace(page, 'Board')
})

test('Back closes the music window with the place it was opened over', async ({ page }) => {
  const editor = page.getByRole('dialog', { name: 'Music composition' })
  await page.goto('/')
  await railButton(page, 'Sequence').click()
  await expectWorkspace(page, 'Sequence')
  await expect.poll(() => pathOf(page)).toBe('/sequence')
  await page.getByRole('button', { name: 'Music library', exact: true }).click()
  await expect(editor).toHaveCount(1)

  await page.goBack()
  await expectWorkspace(page, 'Board')
  await expect(page.getByTestId('board-workspace')).toBeVisible()
  await expect(editor).toHaveCount(0)
  await page.goForward()
  await expectWorkspace(page, 'Sequence')
  await expect(editor).toHaveCount(0)
})

test('Back from drawing a reference returns to the library, not to the drawing', async ({ page }, testInfo) => {
  const name = `Drawn token ${testInfo.project.name} ${Date.now()}`
  const created = await page.request.post('/api/references', { data: { name, category: 'Prop', description: 'A square token for the history journey.', lockedConstraint: 'The token stays square.', accent: '#7a8e9c' } })
  expect(created.ok()).toBe(true)
  const reference = await created.json() as { id: string }
  const drawing = page.getByRole('region', { name: 'Selected revision source' })

  await page.goto('/assets/authorities')
  await expect(libraryView(page, /^References/)).toHaveClass(/active/)
  await page.locator('.authority-library-grid article').filter({ hasText: name }).getByRole('button').first().click()
  await expect.poll(() => pathOf(page)).toBe(`/authority/${reference.id}`)
  await page.getByRole('button', { name: 'Generate new revision' }).click()
  await expect(drawing).toBeVisible()

  await page.goBack()
  await expectWorkspace(page, 'Assets')
  await expect.poll(() => pathOf(page)).toBe('/assets/authorities')
  await expect(libraryView(page, /^References/)).toHaveClass(/active/)
  await expect(drawing).toHaveCount(0)
})
