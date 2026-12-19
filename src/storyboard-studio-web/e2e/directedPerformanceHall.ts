import { expect, type Page } from '@playwright/test'

/**
 * HALL-010 for the directed performance journeys, built through the ordinary
 * routes: a start draft, an actor with a picture, a scene where a knocker
 * swings, and animated takes whose frames the page draws and the server
 * encodes with the FFmpeg it would use for any take.
 */
export function failOnConsoleErrors(page: Page) {
  const errors: string[] = []
  page.on('console', message => { if (message.type() === 'error') errors.push(message.text()) })
  page.on('pageerror', error => errors.push(error.message))
  return () => expect(errors, `Browser errors: ${errors.join('\n')}`).toEqual([])
}

/** Draws a picture in the page and adds it to the library, as an import would. */
export async function uploadImage(page: Page, name: string, color: string) {
  return page.evaluate(async ({ name, color }) => {
    const canvas = document.createElement('canvas'); canvas.width = 1280; canvas.height = 720
    const context = canvas.getContext('2d')!
    context.fillStyle = color; context.fillRect(0, 0, 1280, 720)
    context.fillStyle = '#e8d8b0'; context.fillRect(520, 180, 180, 400)
    const blob = await new Promise<Blob>(resolve => canvas.toBlob(value => resolve(value!), 'image/png'))
    const form = new FormData(); form.append('file', blob, name)
    const response = await fetch('/api/assets/images', { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
    return (await response.json()).id as string
  }, { name, color })
}

/** A new active project with HALL-010: a start draft, an actor with a picture, and a scene where a knocker swings. */
export async function createHall(page: Page, name: string) {
  const created = await (await page.request.post('/api/projects', { data: {
    name, production: name, sequenceCode: 'SQ-01', sequenceName: 'Sequence 1',
    framesPerSecond: 24, aspectRatio: '16:9', deliveryWidth: 1920, deliveryHeight: 1080,
  } })).json()
  await page.request.post(`/api/projects/${created.id}/activate`)
  await page.goto('/')
  const draft = await uploadImage(page, 'hall-010-start-draft.png', '#3a2f28')
  const actorPicture = await uploadImage(page, 'actor.png', '#2c4058')
  const actor = await (await page.request.post('/api/references', { data: {
    name: 'Actor', category: 'Character', description: 'Actor, as approved.', lockedConstraint: 'Keep the actor consistent.', accent: '#8ea6cc', imageAssetId: actorPicture,
  } })).json() as { id: string }
  const shot = await (await page.request.post('/api/shots', { data: {
    code: 'HALL-010', title: 'A noise behind the door', description: 'The character means to enter. A knock changes their mind.', durationFrames: 120,
    camera: 'Locked three-quarter shot', action: 'Reach, pause at the knock, withdraw.', referenceIds: [], constraints: ['The door stays closed.'], initialImageAssetId: draft,
  } })).json() as { id: string; code: string; version: number }
  const versions = await (await page.request.get(`/api/shots/${shot.id}/candidates`)).json() as { id: string; assetId?: string }[]
  const startCandidateId = versions.find(item => item.assetId === draft)!.id
  const scene = await (await page.request.post('/api/scenes', { data: { name: 'Hall' } })).json() as { id: string }
  const opened = await (await page.request.get(`/api/scenes/${scene.id}`)).json()
  const saved = await page.request.put(`/api/scenes/${scene.id}`, { data: {
    expectedVersion: opened.version, name: 'Hall', camera: opened.camera, environment: opened.environment,
    instances: [
      { id: crypto.randomUUID(), assetId: null, name: 'Actor', position: [0, 0.875, 0], rotation: [0, 0, 0], scale: [1, 1, 1],
        placeholder: { shape: 'Person', size: [0.5, 1.75, 0.3], pose: 'Walking', identityMode: 'Exact character', characterReferenceId: actor.id } },
      { id: crypto.randomUUID(), assetId: null, name: 'Knocker', position: [0.9, 1.5, -0.3], rotation: [0, 0, 0], scale: [1, 1, 1],
        placeholder: { shape: 'Box', size: [0.05, 0.12, 0.03] }, motion: { pivot: [0.9, 1.56, -0.3], axis: 'X', fromRadians: 0, toRadians: 0.4, seconds: 2, pingPong: true } },
    ],
  } })
  expect(saved.ok(), await saved.text()).toBe(true)
  return { shot, startCandidateId, sceneId: scene.id }
}

/**
 * The artist renders the shot's blockout still, approves it, then renders its
 * animated take frame by frame. Each variant draws different frames, so two
 * takes are two different videos. Null when the server has no FFmpeg to encode it.
 */
export async function renderTake(page: Page, sceneId: string, shotId: string, variant: number) {
  const studio = await (await page.request.get('/api/studio')).json() as { project: { deliveryWidth: number; deliveryHeight: number }; shots: { id: string; version: number }[] }
  const shot = studio.shots.find(item => item.id === shotId)!
  const scene = await (await page.request.get(`/api/scenes/${sceneId}`)).json()
  const binding = await page.evaluate(async ({ sceneId, shotId, sceneVersion, shotVersion, camera, width, height }) => {
    const canvas = document.createElement('canvas'); canvas.width = width; canvas.height = height
    const context = canvas.getContext('2d')!
    context.fillStyle = '#777'; context.fillRect(0, 0, width, height)
    const blob = await new Promise<Blob>(resolve => canvas.toBlob(value => resolve(value!), 'image/png'))
    const form = new FormData()
    form.append('file', blob, 'blocking-still.png'); form.append('shotId', shotId)
    form.append('expectedSceneVersion', String(sceneVersion)); form.append('expectedShotVersion', String(shotVersion))
    form.append('startTime', '0'); form.append('endTime', '5'); form.append('stillTime', '0'); form.append('camera', JSON.stringify(camera))
    const response = await fetch(`/api/scenes/${sceneId}/shot-stills`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
    return { status: response.status, body: await response.json() as { id: string; shotVersion: number } }
  }, { sceneId, shotId, sceneVersion: scene.version, shotVersion: shot.version, camera: scene.camera, width: studio.project.deliveryWidth, height: studio.project.deliveryHeight })
  expect(binding.status, JSON.stringify(binding.body)).toBe(200)
  const ratified = await page.request.post(`/api/shots/${shotId}/ratify`, { data: { expectedVersion: binding.body.shotVersion, reason: 'The blockout still is the approved staging.' } })
  expect(ratified.ok(), await ratified.text()).toBe(true)
  const prepared = await page.request.post(`/api/scenes/${sceneId}/shot-renders`, { data: { bindingId: binding.body.id } })
  if (prepared.status() === 503) return null
  expect(prepared.ok(), await prepared.text()).toBe(true)
  const render = await prepared.json() as { jobId: string; width: number; height: number; frameCount: number }
  expect(render.frameCount).toBe(120)
  const uploaded = await page.evaluate(async ({ jobId, width, height, frames, variant }) => {
    const canvas = document.createElement('canvas'); canvas.width = width; canvas.height = height
    const context = canvas.getContext('2d')!
    for (let index = 0; index < frames; index++) {
      context.fillStyle = '#6f6f6f'; context.fillRect(0, 0, width, height)
      context.fillStyle = '#b0b0b0'; context.fillRect(Math.round(width * (0.6 - variant * 0.2)), Math.round(height * 0.3 + index), Math.round(width * 0.03), Math.round(height * 0.08))
      const blob = await new Promise<Blob>(resolve => canvas.toBlob(value => resolve(value!), 'image/png'))
      const form = new FormData(); form.append('file', blob, `frame-${String(index).padStart(6, '0')}.png`)
      const response = await fetch(`/api/scene-renders/${jobId}/frames/${index}`, { method: 'POST', headers: { 'X-Storyboard-Studio': '1' }, body: form })
      if (!response.ok) return `frame ${index}: ${response.status} ${await response.text()}`
    }
    return 'ok'
  }, { jobId: render.jobId, width: render.width, height: render.height, frames: render.frameCount, variant })
  expect(uploaded).toBe('ok')
  const complete = await page.request.post(`/api/scene-renders/${render.jobId}/complete`)
  expect(complete.ok(), await complete.text()).toBe(true)
  const completed = await complete.json() as { jobId: string; state: string }
  expect(completed.state).toBe('Completed')
  return { jobId: completed.jobId, bindingId: binding.body.id }
}
