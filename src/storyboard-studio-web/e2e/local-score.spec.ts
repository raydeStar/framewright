import { test, expect } from '@playwright/test'
import AxeBuilder from '@axe-core/playwright'

test('an unconfigured score studio lets the artist write without launching a provider', async ({ page }) => {
  const writes: string[] = []
  page.on('request', request => {
    if (request.method() === 'POST' && /music|generation|jobs/.test(request.url())) writes.push(request.url())
  })
  await page.goto('/')
  await page.getByRole('button', { name: 'Sounds', exact: true }).click()
  await page.getByRole('button', { name: 'Compose music', exact: true }).click()
  const modal = page.getByRole('dialog', { name: 'Music composition' })
  await modal.getByRole('button', { name: /Local instruments/ }).click()
  await expect(modal.locator('.preview-tag')).toHaveText('Local instruments')
  await expect(modal.getByText(/Local instruments are off/)).toBeVisible()
  await modal.getByLabel('Composition title').fill('Proof at the keys')
  await modal.getByRole('button', { name: 'Add section' }).click()
  await expect(modal.getByLabel('Chords')).toHaveCount(2)
  await modal.getByLabel('Arrangement').last().selectOption('rock')
  await modal.getByRole('button', { name: 'Remove section 1' }).click()
  await expect(modal.getByLabel('Arrangement')).toHaveValue('rock')
  await expect(modal.getByRole('button', { name: 'Save local score' })).toBeDisabled()
  const results = await new AxeBuilder({page}).include('.local-score').analyze()
  expect(results.violations.filter(item => item.impact === 'critical' || item.impact === 'serious')).toEqual([])
  await modal.getByRole('button', { name: /New composition/ }).click()
  await expect(modal.getByRole('button', { name: 'Compose editable song' })).toBeDisabled()
  expect(writes).toEqual([])
})

test('a local music link survives reload and closes back to the studio', async ({page}) => {
  await page.goto('/?music=local')
  await expect(page.getByRole('button', {name: 'Save local score'})).toBeVisible()
  await expect(page).toHaveURL(/music=local/)
  await page.reload()
  await expect(page.getByRole('button', {name: 'Save local score'})).toBeVisible()
  await page.getByRole('button', {name: 'Close music composition'}).click()
  await expect(page).not.toHaveURL(/music=local/)
})

test('the sequence opens one local editor and keeps the sequence after reload', async ({page}) => {
  await page.goto('/sequence?music=local')
  const editor = page.getByRole('dialog', {name: 'Music composition'})
  await expect(editor).toHaveCount(1)
  await expect(editor.getByLabel('Composition title')).toBeVisible()
  await page.reload()
  await expect(editor.getByLabel('Composition title')).toBeVisible()
  await page.getByRole('button', {name: 'Close music composition'}).click()
  await expect(page).toHaveURL(/\/sequence$/)
  await page.getByRole('button', {name: 'Music library', exact: true}).click()
  await expect(editor).toHaveCount(1)
  await expect(editor.locator('.preview-tag')).toHaveText('YuE2')
})
