import { revisionTime, revisionTimeInFull } from '../revisionTime'

/**
 * When a revision was made, in the viewer's own time zone: "Nov 26, 2:14 PM",
 * with the full date and zone on hover. Nothing when the date is unknown.
 */
export default function RevisionTime({ at, prefix = '', className = 'revision-time', describe = 'Made' }: {
  at?: string
  /** Words before the date, such as "v8 · ". */
  prefix?: string
  className?: string
  /** How the tooltip opens: "Made", "Newest revision made". */
  describe?: string
}) {
  const shown = revisionTime(at)
  if (!at || !shown) return null
  return <time className={className} dateTime={at} title={`${describe} ${revisionTimeInFull(at)}`} data-testid="revision-time">{prefix}{shown}</time>
}
