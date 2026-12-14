import { expect, test, type Page } from '@playwright/test'

const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })

// Every test leaves the shared sample board, including its revisions, alone.
async function isolated(page: Page, journey: () => Promise<void>) {
  const projects = await (await page.request.get('/api/projects')).json()
  const original = projects.find((p: { isActive: boolean }) => p.isActive)
  const project = await (await page.request.post('/api/projects', { data: {
    name: 'Studio paths ' + Date.now(), production: 'Tools', sequenceCode: 'SQ-01', sequenceName: 'Study',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1920, deliveryHeight: 1080,
  } })).json()
  expect(project.id).toBeTruthy()
  try {
    await page.request.post(`/api/projects/${project.id}/activate`)
    await page.goto('/')
    await expect(button(page, 'Image to video')).toBeVisible()
    await journey()
  } finally {
    await page.request.post(`/api/projects/${original.id}/activate`)
    await page.request.delete(`/api/projects/${project.id}?acceptRatifiedLoss=true`)
  }
}

test('a fresh import becomes the exact video source, then reaches 3D without a re-upload', async ({ page }) => {
  await isolated(page, async () => {
    const actions: string[] = []
    page.on('request', r => {
      if (r.method() === 'POST' && r.url().includes('/api/')) actions.push(new URL(r.url()).pathname)
    })
    await button(page, 'Image to video').click()
    await page.getByLabel('Import source picture').setInputFiles({
      name: 'Story start.png', mimeType: 'image/png',
      buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=', 'base64'),
    })
    await expect(page.getByAltText('First frame')).toBeVisible()
    const preview = (await page.locator('.video-source .shot-intake-preview').boundingBox())!
    const caption = (await page.locator('.video-source strong').boundingBox())!
    expect(preview.x + preview.width).toBeLessThan(caption.x)
    await page.getByLabel('What moves in the shot?').fill('The camera lifts above the harbor.')
    await button(page, 'Add shot and set up video').click()
    await expect(page.getByLabel('Motion and directing brief')).toHaveValue(/above the harbor/)
    const [source] = await (await page.request.get('/api/assets')).json()
    const saved = await (await page.request.get('/api/studio')).json()
    expect(saved.shots).toHaveLength(1)
    expect(saved.shots[0].currentAssetId).toEqual(source.id)
    expect(saved.shots[0].stage).toBe('Draft')
    await page.getByRole('dialog').getByText('Cancel', { exact: true }).click()
    await page.reload()
    await expect(page.getByTestId('shot-workspace')).toBeVisible()
    await button(page, 'Review').click()
    await expect(page.locator('.compare-single')).toBeVisible()
    await expect(page.getByRole('slider', { name: 'Comparison wipe' })).toHaveCount(0)
    await button(page, 'Board').click()
    await button(page, 'Image to 3D').click()
    await page.getByRole('dialog').getByRole('button', { name: /Story start/ }).click()
    await expect(page.getByTestId('model-from-reference')).toBeFocused()
    await expect(page.getByTestId('model-generation-readiness')).toBeInViewport()
    expect(page.url()).toContain(source.id)
    await button(page, 'Back to image tools').click()
    await button(page, 'Image to video').click()
    await expect(page.getByRole('img', { name: 'First frame' })).toHaveAttribute('src', source.contentUrl)
    await page.getByRole('dialog').getByText('Cancel', { exact: true }).click()
    expect(actions.filter(path => path === '/api/assets/images')).toHaveLength(1)
    expect(actions.filter(path => path === '/api/shots')).toHaveLength(1)
    expect(actions.filter(path => /generation$|\/jobs|\/review|dispatch/.test(path))).toEqual([])
    expect((await (await page.request.get('/api/studio')).json()).jobs).toHaveLength(0)
  })
})

test('preparing a sketch does not start a duplicate autosave before reload', async ({ page }) => {
  await page.clock.install()
  await isolated(page, async () => {
    const response = await page.request.post('/api/shots', { data: {
      code: 'SH-PAD', title: 'Rooftops', description: 'A bird takes flight.', durationFrames: 72,
      camera: 'Wide', action: 'Glide', referenceIds: [], constraints: [],
    } })
    expect(response.ok()).toBe(true)
    const shot = await response.json()
    await page.goto('/shot/' + shot.id)
    await page.locator('.shot-toolbar-actions').getByRole('button', { name: 'Sketch' }).click()
    const brief = page.getByRole('textbox', { name: 'Creative brief' })
    await brief.fill('The bird flies above the harbor.')
    await expect(page.getByText(/Saved to studio/)).toBeVisible()
    const attempts: number[] = []
    page.on('request', request => {
      if (request.method() === 'PUT' && request.url().endsWith('/' + shot.id + '/sketch')) {
        attempts.push(request.postDataJSON().expectedRevision)
      }
    })
    await button(page, 'Generate draft in ComfyUI').click()
    await expect(page.getByRole('alert')).toContainText('ComfyUI image generation is turned off')
    // Advance through the 550 ms debounce and drain pending network events.
    await page.clock.fastForward(1500)
    await page.evaluate(async () => { await fetch('/api/studio') })
    expect(attempts).toHaveLength(1)
    const updatedBrief = 'The bird turns toward home.'
    const persisted = page.waitForResponse(response =>
      response.url().endsWith('/' + shot.id + '/sketch') && response.request().method() === 'PUT'
      && response.request().postDataJSON().creativeBrief === updatedBrief)
    await brief.fill(updatedBrief)
    const update = await persisted
    expect(update.ok()).toBe(true)
    expect(await update.json()).toMatchObject({ creativeBrief: updatedBrief, revision: attempts[0] + 2 })
    await expect(page.getByText(/Saved to studio/)).toBeVisible()
    expect(attempts).toEqual([attempts[0], attempts[0] + 1])
  })
})

test('Create, feature discovery, keyboard search and music work before the first shot', async ({ page }) => {
  await isolated(page, async () => {
    await button(page, 'Create and explore').click()
    await button(page, 'New & updated').click()
    await expect(page.getByRole('dialog').getByText('Drawing pad')).toBeVisible()
    await page.getByRole('searchbox', { name: 'Search tools' }).fill('model')
    await expect(page.locator('.tool-tile')).toHaveCount(1)
    await page.keyboard.press('Escape')
    await button(page, 'Open command palette').click()
    await page.getByRole('combobox', { name: 'Find a shot or workspace' }).fill('compose')
    await page.keyboard.press('Enter')
    await expect(page.getByTestId('music-composition-workspace')).toBeVisible()
    const music = page.getByRole('dialog', { name: 'Music composition' })
    await expect(music).toHaveCount(1)
    await music.getByRole('button', { name: /Local instruments/ }).click()
    await expect(music.getByLabel('Composition title')).toBeVisible()
    await page.keyboard.press('Escape')
    await button(page, 'New image').click()
    await expect(page.getByRole('dialog', { name: 'New asset' })).toBeVisible()
    await page.keyboard.press('Escape')
    await button(page, 'Sounds').click()
    await expect(page.getByRole('heading', { name: 'Sound & music' })).toBeVisible()
    await button(page, 'Connect sources').click()
    await expect(page.getByTestId('sfx-sources')).toBeVisible()
    await button(page, 'Close sources').click()
    await button(page, 'Open audio library').click()
    await expect(page).toHaveURL(/\/assets\/audio$/)
  })
})

test('drawing pad composites visible layers at output resolution and reopens the editable draft', async ({ page }) => {
  await isolated(page, async () => {
    const launch = async () => {
      await button(page, 'Create and explore').click()
      await page.getByRole('dialog').getByText('Drawing pad', { exact: true }).click()
      await expect(page.getByLabel('Drawing name')).toBeVisible()
    }
    await launch()
    await page.getByLabel('Drawing name').fill('Night crossing')
    const canvas = page.locator('.sketch-stage canvas')
    const sample = () => canvas.evaluate((el: HTMLCanvasElement) =>
      Array.from(el.getContext('2d')!.getImageData(el.width / 2, el.height / 2, 1, 1).data))
    const stroke = async (vertical: boolean) => {
      const box = (await canvas.boundingBox())!
      const move = (a: number) => page.mouse.move(box.x + box.width * (vertical ? .5 : a), box.y + box.height * (vertical ? a : .5))
      await move(.2)
      await page.mouse.down()
      await move(.8)
      await page.mouse.up()
    }
    await page.getByLabel('Brush size').press('End')
    await stroke(false)
    const base = [32, 39, 55, 255]
    await expect.poll(sample).toEqual(base)
    await button(page, 'Add ink layer').click()
    await button(page, 'Use #e67e5f ink').click()
    await button(page, 'Line tool').click()
    await stroke(true)
    await expect.poll(sample).toEqual([230, 126, 95, 255])
    await button(page, 'Lock Layer 2').click()
    await button(page, 'Eraser tool').click()
    await canvas.click()
    await expect(page.getByRole('alert')).toContainText('unlocked layer')
    await button(page, 'Unlock Layer 2').click()
    await canvas.click()
    await expect.poll(sample).toEqual(base)
    await button(page, 'Undo sketch action').click()
    await expect.poll(sample).toEqual([230, 126, 95, 255])
    await button(page, 'Hide Layer 2').click()
    await expect.poll(sample).toEqual(base)
    await button(page, 'Zoom in').click()
    await expect(page.locator('.canvas-zoom output')).toHaveText('125%')
    await button(page, 'Fit canvas').click()
    await expect(page.locator('.canvas-zoom output')).toHaveText('100%')
    await page.reload()
    await launch()
    await expect(page.getByLabel('Drawing name')).toHaveValue('Night crossing')
    await expect(button(page, 'Show Layer 2')).toBeVisible()
    await expect.poll(sample).toEqual(base)
    await button(page, 'Save to Assets').click()
    await expect(page.getByRole('region', { name: 'Use this image' })).toBeVisible()
    const [saved] = await (await page.request.get('/api/assets')).json()
    expect(saved.displayName).toContain('Night crossing')
    const rendered = await page.evaluate(async url => {
      const image = new Image()
      image.src = url
      await image.decode()
      const context = document.createElement('canvas').getContext('2d')!
      context.drawImage(image, -image.width / 2, -image.height / 2)
      return [image.width, image.height, ...context.getImageData(0, 0, 1, 1).data]
    }, saved.contentUrl)
    expect(rendered).toEqual([1920, 1080, ...base])
    await button(page, 'Board').click()
    const recent = page.getByRole('region', { name: 'Project library' })
    await recent.getByRole('button', { name: /Night crossing/ }).click()
    await expect(page).toHaveURL(new RegExp('/assets/images/' + saved.id))
    await button(page, 'Board').click()
    await button(page, 'Open command palette').click()
    await page.getByRole('combobox', { name: 'Find a shot or workspace' }).fill('Night crossing')
    await expect(page.getByRole('group', { name: 'Matching assets' }).getByRole('option')).toHaveCount(1)
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(new RegExp('/assets/images/' + saved.id))
    await button(page, 'Draw over').click()
    await expect(page.getByAltText('Imported sketch underlay')).toHaveAttribute('src', saved.contentUrl)
    await expect(page.getByRole('button', { name: /Ink 0 marks/ })).toBeVisible()
    expect((await (await page.request.get('/api/studio')).json()).jobs).toHaveLength(0)
  })
})
