import type { ShotSummary } from './types'

/** The words an artist reads for each approval state, the same on every screen. */
export const approvalWords: Record<ShotSummary['approval'], string> = { Working: 'Working', NeedsWork: 'Needs work', Ratified: 'Approved' }
