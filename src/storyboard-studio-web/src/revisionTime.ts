/**
 * When a revision was made, in the reviewer's own time zone and in words they
 * read at a glance: "Nov 26, 2:14 PM", with the year only when it is not this
 * year. The server sends instants with their offset, so the browser does the
 * converting. Presentation only.
 */

export interface TimeOptions {
  /** What "this year" is measured against. */
  now?: Date
  /** The browser's own when left out. */
  locale?: string
  /** The browser's own when left out. Tests pin one. */
  timeZone?: string
}

function instant(iso: string | undefined) {
  if (!iso) return undefined
  const at = new Date(iso)
  return Number.isNaN(at.getTime()) ? undefined : at
}

/** "Nov 26, 2:14 PM"; "Nov 26, 2025, 2:14 PM" from another year; empty for no date. */
export function revisionTime(iso: string | undefined, { now = new Date(), locale, timeZone }: TimeOptions = {}) {
  const at = instant(iso)
  if (!at) return ''
  const year = (date: Date) => new Intl.DateTimeFormat('en-US', { year: 'numeric', timeZone }).format(date)
  return new Intl.DateTimeFormat(locale, {
    month: 'short', day: 'numeric', ...(year(at) === year(now) ? {} : { year: 'numeric' }),
    hour: 'numeric', minute: '2-digit', timeZone,
  }).format(at)
}

/** The whole moment with its zone, for a tooltip: "Thursday, November 26, 2026 at 2:14 PM MST". */
export function revisionTimeInFull(iso: string | undefined, { locale, timeZone }: TimeOptions = {}) {
  const at = instant(iso)
  if (!at) return ''
  return new Intl.DateTimeFormat(locale, {
    weekday: 'long', year: 'numeric', month: 'long', day: 'numeric',
    hour: 'numeric', minute: '2-digit', timeZoneName: 'short', timeZone,
  }).format(at)
}
