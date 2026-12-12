import { test } from 'node:test'
import assert from 'node:assert/strict'
import { castAppearances, castCharacters, castIsIncomplete, castPerson, describeCast, setCardRole } from '../src/sceneCast.ts'
import type { ReferenceSummary, ScenePlaceholderSummary } from '../src/types.ts'

const reference = (id: string, name: string, category: string): ReferenceSummary => ({
  id, name, category, description: '', version: 1, status: 'Approved', accent: '#888888', lockedConstraint: '', visualVariant: 0,
})
const references = [reference('pilot', 'Pilot', 'Character'), reference('jacket', 'Flight jacket', 'Wardrobe'), reference('guard', 'Guard', 'Role'), reference('harbour', 'Harbour', 'Location')]
const person: ScenePlaceholderSummary = { shape: 'Person', size: [0.5, 1.75, 0.3], pose: 'Neutral' }
const card: ScenePlaceholderSummary = { shape: 'Card', size: [4, 2, 0.01], imageAssetId: 'image', imageUrl: '/api/assets/image/content' }

test('an uncast person keeps only the fields it had before casting', () => {
  const unchanged = castPerson(person, { identityMode: 'Unique person', wardrobeReferenceId: null })
  assert.deepEqual(unchanged, person)
  assert.equal(describeCast(unchanged, references), undefined)
})

test('a character belongs only to an exact-character figure', () => {
  const exact = castPerson(castPerson(person, { identityMode: 'Exact character' }), { characterReferenceId: 'pilot' })
  assert.deepEqual(exact, { ...person, identityMode: 'Exact character', characterReferenceId: 'pilot' })
  assert.equal(describeCast(exact, references), 'Pilot')

  // Making the figure anonymous drops the face it no longer carries, and
  // making it exact again asks for the character afresh.
  const anonymous = castPerson(exact, { identityMode: 'Anonymous' })
  assert.deepEqual(anonymous, { ...person, identityMode: 'Anonymous' })
  const again = castPerson(anonymous, { identityMode: 'Exact character' })
  assert.equal(again.characterReferenceId, undefined)
  assert.ok(castIsIncomplete(again))
  assert.equal(describeCast(again, references), 'character not chosen')
})

test('an appearance can dress any figure and is said by name', () => {
  const dressed = castPerson(castPerson(person, { identityMode: 'Anonymous' }), { wardrobeReferenceId: 'jacket' })
  assert.equal(describeCast(dressed, references), 'anonymous, wearing Flight jacket')
  const unique = castPerson(person, { wardrobeReferenceId: 'guard' })
  assert.equal(describeCast(unique, references), 'wearing Guard')
  assert.deepEqual(castPerson(unique, { wardrobeReferenceId: '' }), person)
})

test('an authority this project does not hold is said so, not shown as an id', () => {
  const stray = { ...person, identityMode: 'Exact character', characterReferenceId: 'elsewhere', wardrobeReferenceId: 'missing' }
  assert.equal(describeCast(stray, references), 'a character not in this project, wearing an appearance not in this project')
})

test('only characters can be cast, and appearances follow the Sketch blocker', () => {
  assert.deepEqual(castCharacters(references).map(x => x.id), ['pilot'])
  assert.deepEqual(castAppearances(references).map(x => x.id), ['pilot', 'jacket', 'guard'])
})

test('a card is a plate unless it is replaced, and the plate is stored as nothing', () => {
  const replaced = setCardRole(card, 'Replace')
  assert.deepEqual(replaced, { ...card, cardRole: 'Replace' })
  assert.equal(describeCast(replaced, references), 'replaced in the finished frame')
  assert.deepEqual(setCardRole(replaced, 'Plate'), card)
  assert.equal(describeCast(card, references), undefined)
})

test('cast and card roles never land on the wrong shape', () => {
  const box: ScenePlaceholderSummary = { shape: 'Box', size: [1, 1, 1] }
  assert.equal(castPerson(box, { identityMode: 'Anonymous' }), box)
  assert.equal(setCardRole(person, 'Replace'), person)
  assert.equal(castPerson(card, { wardrobeReferenceId: 'jacket' }), card)
  assert.equal(describeCast(box, references), undefined)
})
