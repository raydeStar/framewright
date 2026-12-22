import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'

type ProjectRow = { id: string; name: string; isActive: boolean }

async function expectNoSeriousViolations(page: Page) {
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag22aa']).analyze()
  expect(violations.filter(v => v.impact === 'serious' || v.impact === 'critical')).toEqual([])
}

test('every empty screen in a new project offers its own next step', async ({ page }) => {
  const projects = await (await page.request.get('/api/projects')).json() as ProjectRow[]
  const original = projects.find(project => project.isActive)!
  const name = `Newcomer ${Date.now()}`
  const rail = page.getByRole('navigation', { name: 'Production workspaces' })
  let createdId = ''
  try {
    const created = await (await page.request.post('/api/projects', { data: {
      name, production: name, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
      framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1920, deliveryHeight: 1080,
    } })).json()
    createdId = created.id
    await page.request.post(`/api/projects/${createdId}/activate`)
    await page.goto('/')

    // References: the empty board starts the first one itself.
    await page.getByRole('tab', { name: /References/ }).click()
    await page.getByTestId('empty-board').getByRole('button', { name: 'Add your first reference' }).click()
    const reference = page.getByRole('dialog')
    await expect(reference.getByLabel('Must never change')).toBeVisible()
    await expect(reference.getByRole('button', { name: 'Create reference', exact: true })).toBeInViewport({ ratio: 1 })
    await reference.getByRole('button', { name: 'Cancel', exact: true }).click()

    // World: the board leads here, and the starter text says it is only a start.
    await page.getByRole('tab', { name: /Shots/ }).click()
    await page.getByTestId('empty-board').getByRole('button', { name: 'Set the look in World' }).click()
    await expect(page.getByRole('heading', { name: 'World settings' })).toBeVisible()
    const starter = page.getByText('This is the text every new project starts with.', { exact: false })
    await expect(starter).toBeVisible()
    await expectNoSeriousViolations(page)
    // Everything sent ahead of a shot is one press away, not hidden.
    await expect(page.getByText('PROJECT WORLD SETTINGS', { exact: false })).toHaveCount(0)
    await page.getByRole('button', { name: /See the full text/ }).click()
    await expect(page.getByText('PROJECT WORLD SETTINGS', { exact: false })).toContainText('Skychasers is an arcane')
    await page.getByRole('textbox', { name: /^The world/ }).fill('A fishing village on a cold coast, around 1920.')
    await expect(starter).toHaveCount(0)
    await page.getByRole('button', { name: 'Save world settings' }).click()
    await expect(page.getByRole('button', { name: 'World settings saved' })).toBeDisabled()
    const { project } = await (await page.request.get('/api/studio')).json()
    expect(project.worldCanon).toBe('A fishing village on a cold coast, around 1920.')

    // Scene: an empty stage explains itself until something stands on it.
    await rail.getByRole('button', { name: 'Scene', exact: true }).click()
    await page.getByRole('button', { name: 'Create a scene' }).click()
    const hint = page.getByTestId('scene-stage-hint')
    await expect(hint).toBeVisible()
    await page.getByRole('button', { name: 'Add person stand-in' }).click()
    await expect(hint).toHaveCount(0)
    await page.getByTestId('scene-save').click()
    await expect(page.getByTestId('scene-save')).toContainText('Saved')
  } finally {
    await page.request.post(`/api/projects/${original.id}/activate`)
    if (createdId) await page.request.delete(`/api/projects/${createdId}?acceptRatifiedLoss=true`)
  }
})

test('the header, Review and dialog buttons are all in view without scrolling', async ({ page }) => {
  await page.goto('/')
  const rail = page.getByRole('navigation', { name: 'Production workspaces' })

  // The Board is home, so it shows no way back to itself.
  await expect(page.getByTestId('board-workspace')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Return to shot board' })).toHaveCount(0)
  for (const name of ['Search studio', 'Settings', 'Create and explore']) {
    await expect(page.getByRole('button', { name, exact: true })).toBeInViewport({ ratio: 1 })
  }

  await rail.getByRole('button', { name: 'Review', exact: true }).click()
  const review = page.getByTestId('review-workspace')
  await expect(review.getByText('Checks before approval')).toBeVisible()
  // The decision names a version when there is one to choose, and there may be a third button beside it.
  await expect(review.getByRole('button', { name: /^Choose (this revision|v\d+)/ })).toBeVisible()
  for (const button of await review.locator('.decision-panel').getByRole('button').all()) {
    await expect(button).toBeInViewport({ ratio: 1 })
  }

  await rail.getByRole('button', { name: 'Sequence', exact: true }).click()
  await page.getByRole('button', { name: 'Add audio', exact: true }).click()
  const audio = page.getByRole('dialog')
  await expect(audio.getByRole('heading', { name: 'Add audio clip' })).toBeInViewport({ ratio: 1 })
  await expect(audio.getByRole('button', { name: 'Cancel', exact: true })).toBeInViewport({ ratio: 1 })
  expect(await audio.evaluate(node => node.scrollWidth - node.clientWidth)).toBeLessThanOrEqual(1)
  await audio.getByRole('button', { name: 'Cancel', exact: true }).click()
  await expect(audio).toHaveCount(0)
})
