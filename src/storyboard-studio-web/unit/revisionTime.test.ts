import { test } from 'node:test'
import assert from 'node:assert/strict'
import { revisionTime, revisionTimeInFull } from '../src/revisionTime.ts'

// ICU puts a narrow no-break space before AM/PM; read it as a space.
const plain = (text: string) => text.replace(/\s/g, ' ')
const now = new Date('2026-11-28T18:00:00Z')

test('a revision reads as month, day and time in the viewer\'s own zone, not an ISO string', () => {
  // 19:36 UTC is 12:36 in Denver (MST, UTC-7) the same day.
  const at = '2026-11-26T19:36:13.5506802+00:00'
  assert.equal(plain(revisionTime(at, { now, locale: 'en-US', timeZone: 'America/Denver' })), 'Nov 26, 12:36 PM')
  assert.equal(plain(revisionTime(at, { now, locale: 'en-US', timeZone: 'UTC' })), 'Nov 26, 7:36 PM')
  assert.equal(plain(revisionTime(at, { now, locale: 'en-US', timeZone: 'Asia/Tokyo' })), 'Nov 27, 4:36 AM')
})

test('the zone decides the day as well as the hour', () => {
  // Five past midnight in London is still the evening before in Denver.
  const at = '2026-11-26T00:05:00Z'
  assert.equal(plain(revisionTime(at, { now, locale: 'en-US', timeZone: 'Europe/London' })), 'Nov 26, 12:05 AM')
  assert.equal(plain(revisionTime(at, { now, locale: 'en-US', timeZone: 'America/Denver' })), 'Nov 25, 5:05 PM')
})

test('the year is shown only when it is not this year', () => {
  assert.equal(plain(revisionTime('2025-12-31T20:00:00Z', { now, locale: 'en-US', timeZone: 'UTC' })), 'Dec 31, 2025, 8:00 PM')
  assert.equal(plain(revisionTime('2026-01-01T09:00:00Z', { now, locale: 'en-US', timeZone: 'UTC' })), 'Jan 1, 9:00 AM')
  // New Year's Eve in Denver is already next year in UTC: the viewer's year counts.
  assert.equal(plain(revisionTime('2026-01-01T03:00:00Z', { now, locale: 'en-US', timeZone: 'America/Denver' })), 'Dec 31, 2025, 8:00 PM')
})

test('the tooltip has the whole moment and the zone it is in', () => {
  assert.equal(plain(revisionTimeInFull('2026-11-26T19:36:13Z', { locale: 'en-US', timeZone: 'America/Denver' })),
    'Thursday, November 26, 2026 at 12:36 PM MST')
})

test('no date, or a broken one, shows nothing rather than "Invalid Date"', () => {
  assert.equal(revisionTime(undefined), '')
  assert.equal(revisionTime(''), '')
  assert.equal(revisionTime('not a date'), '')
  assert.equal(revisionTimeInFull('not a date'), '')
})
