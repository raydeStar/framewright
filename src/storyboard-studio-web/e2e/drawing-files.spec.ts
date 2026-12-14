import { test, expect } from '@playwright/test'
import AxeBuilder from '@axe-core/playwright'

test('a new canvas leaves the original editable in a narrow window', async ({ page }) => {
  const posts: string[] = []
  page.on('request', request => {
    if (request.method() === 'POST') posts.push(new URL(request.url()).pathname)
  })
  await page.setViewportSize({ width: 600, height: 940 })
  await page.goto('/')
  const press = (name: string) => page.getByRole('button', { name, exact: true }).click()
  await press('Create and explore')
  const first = page.locator('.tool-tile').first()
  await expect(first).toBeVisible()
  expect(await first.evaluate(el => el.scrollHeight - el.clientHeight)).toBeLessThanOrEqual(1)
  await press('New & updated')
  await page.getByRole('dialog').getByText('Drawing pad', { exact: true }).click()
  await page.getByLabel('Drawing name').fill('Cliff study')
  const paper = page.locator('.sketch-stage canvas')
  await paper.click()
  await press('New or open drawing')
  await page.getByLabel('New drawing name').fill('Cliff close-up')
  await page.getByRole('button', { name: /Portrait/ }).click()
  await press('New drawing')
  await expect(page.getByText(/1080 × 1920 PNG/)).toBeVisible()
  const box = (await paper.boundingBox())!
  expect(box.width / box.height).toBeCloseTo(9 / 16, 2)
  await press('New or open drawing')
  await page.getByRole('button', { name: /Cliff study/ }).click()
  await expect(page.getByLabel('Drawing name')).toHaveValue('Cliff study')
  await expect(page.getByRole('button', { name: /Ink 1 mark/ })).toBeVisible()
  await expect(page.getByText(/1920 × 1080 PNG/)).toBeVisible()
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag22aa']).analyze()
  expect(violations.filter(v => v.impact === 'serious' || v.impact === 'critical')).toEqual([])
  expect(posts.filter(path => /generation|\/jobs|\/review|\/assets\/images/.test(path))).toEqual([])
})
