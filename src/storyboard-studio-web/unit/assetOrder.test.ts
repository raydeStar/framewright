import { test } from 'node:test'
import assert from 'node:assert/strict'
import { newestRevisionOf, newestRevisions, sortLibrary } from '../src/assetOrder.ts'
import type { AssetSummary } from '../src/types.ts'

const asset = (overrides: Partial<AssetSummary> = {}): AssetSummary => ({
  id: 'a1', projectId: 'p1', kind: 'Model', originalFileName: 'chest.glb', mimeType: 'model/gltf-binary', bytes: 10,
  contentHash: 'h', contentUrl: '/api/assets/a1/content', createdAt: '2026-11-20T00:00:00Z', displayName: 'Chest',
  tags: [], notes: '', source: 'Imported', isArchived: false, updatedAt: '2026-11-20T00:00:00Z', isCurrentRevision: true,
  revisionPrompt: '', revisionEngine: '', preparationAcceptedBy: '', preparationAcceptanceNote: '',
  preparationTopologyChanged: false, reviewDecision: 'Pending', reviewNote: '', reviewAnswersNote: '',
  ...overrides,
})

/** The cards the library shows: each stack's current revision, and lone assets. */
const cards = (assets: AssetSummary[]) => assets.filter(item => !item.revisionFamilyId || item.isCurrentRevision)
const names = (assets: AssetSummary[]) => assets.map(item => item.displayName)

// A counter whose first revision is still current while later ones were added
// after a lantern was imported, the way the vendor counter's revisions 2-8 were.
const counter = [
  asset({ id: 'c1', displayName: 'Counter', revisionFamilyId: 'counter', revisionNumber: 1, isCurrentRevision: true, createdAt: '2026-11-26T05:07:56Z' }),
  asset({ id: 'c2', displayName: 'Counter', revisionFamilyId: 'counter', revisionNumber: 2, isCurrentRevision: false, createdAt: '2026-11-26T18:13:21Z' }),
  asset({ id: 'c8', displayName: 'Counter', revisionFamilyId: 'counter', revisionNumber: 8, isCurrentRevision: false, createdAt: '2026-11-26T19:36:13Z' }),
]
const lantern = asset({ id: 'l1', displayName: 'Lantern', createdAt: '2026-11-26T12:00:00Z' })
const crate = asset({ id: 'k1', displayName: 'Crate', createdAt: '2026-11-25T09:00:00Z' })
const library = [...counter, lantern, crate]

test('newest first is by when a stack last had a revision made, not when its shown revision was', () => {
  const ordered = sortLibrary(cards(library), 'newest', newestRevisions(library))
  // The counter's v1 is older than the lantern, but its v8 is newer.
  assert.deepEqual(names(ordered), ['Counter', 'Lantern', 'Crate'])
  // The card is still the current revision; only its place changed.
  assert.equal(ordered[0].id, 'c1')
})

test('a model that is given a new revision rises to the top', () => {
  const before = sortLibrary(cards(library), 'newest', newestRevisions(library))
  assert.equal(names(before).indexOf('Crate'), 2)
  const crateV2 = asset({ id: 'k2', displayName: 'Crate', revisionFamilyId: 'crate', revisionNumber: 2, isCurrentRevision: false, createdAt: '2026-11-28T10:00:00Z' })
  const later = [...counter, lantern, { ...crate, revisionFamilyId: 'crate', revisionNumber: 1 }, crateV2]
  assert.deepEqual(names(sortLibrary(cards(later), 'newest', newestRevisions(later))), ['Crate', 'Counter', 'Lantern'])
})

test('a card tells which revision is the newest and when it was made', () => {
  const newest = newestRevisions(library)
  assert.deepEqual(newestRevisionOf(counter[0], newest), { assetId: 'c8', createdAt: '2026-11-26T19:36:13Z', revisionNumber: 8 })
  assert.deepEqual(newestRevisionOf(lantern, newest), { assetId: 'l1', createdAt: '2026-11-26T12:00:00Z', revisionNumber: 1 })
})

test('an archived revision was set aside, so it does not lift its stack', () => {
  const rejected = asset({ id: 'c9', displayName: 'Counter', revisionFamilyId: 'counter', revisionNumber: 9, isCurrentRevision: false, isArchived: true, createdAt: '2026-11-28T09:00:00Z' })
  const withRejected = [...library, rejected, asset({ id: 'n1', displayName: 'Newer lamp', createdAt: '2026-11-27T00:00:00Z' })]
  assert.deepEqual(names(sortLibrary(cards(withRejected), 'newest', newestRevisions(withRejected))), ['Newer lamp', 'Counter', 'Lantern', 'Crate'])
})

test('times are compared as instants, whatever offset they were written with', () => {
  const east = asset({ id: 'e1', displayName: 'East', createdAt: '2026-11-26T20:00:00+05:00' }) // 15:00 UTC
  const west = asset({ id: 'w1', displayName: 'West', createdAt: '2026-11-26T09:00:00-07:00' }) // 16:00 UTC
  assert.deepEqual(names(sortLibrary([east, west], 'newest', newestRevisions([east, west]))), ['West', 'East'])
})

test('name and media-type sorts are as they were', () => {
  const image = asset({ id: 'i1', kind: 'Image', displayName: 'Banner', createdAt: '2026-11-28T00:00:00Z' })
  const all = [...library, image]
  assert.deepEqual(names(sortLibrary(cards(all), 'name', newestRevisions(all))), ['Banner', 'Counter', 'Crate', 'Lantern'])
  assert.deepEqual(names(sortLibrary(cards(all), 'type', newestRevisions(all))), ['Banner', 'Counter', 'Crate', 'Lantern'])
  assert.deepEqual(names(sortLibrary(cards([lantern, image]), 'type', newestRevisions([lantern, image]))), ['Banner', 'Lantern'])
})
