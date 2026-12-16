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

test('the listening room compares project recordings even with generation off', async ({page}) => {
  const assets = ['Low', 'High'].map((displayName,i)=>({
    id:'clip'+i, projectId:'test', kind:'Audio', displayName, originalFileName:'tune.wav',
    bytes:192044, durationSeconds:i?2:null, contentUrl:'/test-tone-'+i+'.wav'
  }))
  await page.route('**/api/assets', route=>route.fulfill({json:assets}))
  await page.route('**/test-tone-*.wav', route=>{
    const wav=Buffer.alloc(192044)
    wav.write('RIFF');wav.writeUInt32LE(wav.length-8,4);wav.write('WAVEfmt ',8)
    wav.writeUInt32LE(16,16);wav.writeUInt16LE(1,20);wav.writeUInt16LE(1,22)
    wav.writeUInt32LE(48000,24);wav.writeUInt32LE(96000,28);wav.writeUInt16LE(2,32)
    wav.writeUInt16LE(16,34);wav.write('data',36);wav.writeUInt32LE(wav.length-44,40)
    const freq=route.request().url().includes('1.wav')?440:220
    for(let i=0;i<96000;i++) wav.writeInt16LE(Math.round(2048*Math.sin(i*2*Math.PI*freq/48000)),44+i*2)
    return route.fulfill({body:wav, contentType:'audio/wav'})
  })
  await page.goto('/?music=local')
  await page.getByRole('button',{name:'Listening room',exact:true}).click()
  const room=page.locator('.listening-room')
  await room.getByLabel('Take A').selectOption('clip0')
  await room.getByLabel('Take B').selectOption('clip1')
  const webAudio = await page.evaluate(()=>typeof AudioContext!=='undefined' && typeof OfflineAudioContext!=='undefined')
  if (!webAudio) {
    await expect(room.getByText(/Level matching, loops and synchronized switching are unavailable/)).toBeVisible()
    await expect(room.locator('audio')).toHaveAttribute('src','/test-tone-1.wav')
    await room.getByRole('button',{name:'A Low'}).click()
    await expect(room.locator('audio')).toHaveAttribute('src','/test-tone-0.wav')
    await expect(room.getByText('A · Low')).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(room).toHaveCount(0)
    return
  }
  await expect(room.getByText(/LUFS/)).toBeVisible()
  await room.getByRole('button',{name:'Loop 8 bars'}).click()
  await room.getByRole('button',{name:'Play',exact:true}).click()
  await expect(room.getByRole('button',{name:'Pause',exact:true})).toBeVisible()
  await room.getByRole('button',{name:'A Low'}).click()
  await expect(room.getByText('A · Low')).toBeVisible()
  await expect(room.getByRole('button',{name:'Pause',exact:true})).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(room).toHaveCount(0)
  await expect(page.getByRole('button',{name:'Save local score'})).toBeVisible()
})
