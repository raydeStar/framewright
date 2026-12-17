import type { ShotVideoChoiceSummary, VideoGuideTakeSummary, VideoPlanMediaSummary, VideoPlanSummary } from './types'

/**
 * V01 · words for the video panel's destinations. Every value comes from the
 * server's plan; nothing here knows any one destination, so a newly
 * registered profile shows up without a change to the panel.
 */

const seconds = (value: number) => `${Number(value.toFixed(2))} s`
const shortHash = (hash: string) => hash.slice(0, 8)

/** A take in one line, as the guide picker lists it. */
export function describeGuideTake(take: VideoGuideTakeSummary) {
  const marks = [take.pinned ? 'pinned' : undefined, take.newest ? 'newest' : undefined].filter(Boolean)
  return `${take.frameCount} frames at ${take.framesPerSecond} fps · ${seconds(take.seconds)} · scene v${take.sceneVersion} · ${shortHash(take.contentHash)}${marks.length ? ` · ${marks.join(', ')}` : ''}`
}

/** The guide as one destination reads it, including any frames it never reaches. */
export function describePlanGuide(plan: VideoPlanSummary) {
  if (!plan.followsPerformance || plan.guideFrames <= 0) return undefined
  const guide = `${plan.guideFrames} frames at ${plan.framesPerSecond} fps · ${seconds(plan.guideFrames / plan.framesPerSecond)}`
  if (plan.guideFramesRead <= 0) return guide
  const read = plan.unreadGuideFrames > 0
    ? `${plan.shortName} follows its first ${plan.guideFramesRead} frames (${seconds(plan.guideFramesRead / plan.framesPerSecond)})`
    : `${plan.shortName} follows all ${plan.guideFramesRead} frames`
  return `${guide} · ${read}`
}

/** Frames of the guide a destination never reads, said plainly; undefined when it reads them all. */
export function describeLostFrames(plan: VideoPlanSummary) {
  if (plan.unreadGuideFrames <= 0) return undefined
  const first = plan.guideFramesRead
  const last = plan.guideFrames - 1
  return `Guide frames ${first}–${last} (${plan.unreadGuideFrames}) are not followed.`
}

export function planStatusLabel(plan: VideoPlanSummary) {
  const status = plan.status === 'NeedsDecision' ? 'Needs decision' : plan.status
  return plan.followsPerformance && !plan.canPrepare && plan.status !== 'Unavailable' ? `${status} · planning only` : status
}

/** What it would cost to try once, or that it costs nothing. */
export function describeEstimate(plan: VideoPlanSummary) {
  if (plan.estimatedUsdCents === null || plan.estimatedUsdCents === undefined) return undefined
  if (plan.estimatedUsdCents === 0) return 'No charge: it runs on this computer.'
  return `About $${(plan.estimatedUsdCents / 100).toFixed(2)} an attempt${plan.pricingDate ? ` (prices as of ${plan.pricingDate})` : ''}. Nothing is spent until a separate approval.`
}

/** One file it receives: its tag or role, then what it is. */
export function describeSend(media: VideoPlanMediaSummary) {
  const role = media.role.charAt(0).toUpperCase() + media.role.slice(1)
  return { label: media.tag ?? role, detail: `${media.name}${media.silent ? ' · silent' : ''}` }
}

/** The destination to show first: the saved one, else the first that can be prepared, else the first that can follow. */
export function initialDestination(plans: readonly VideoPlanSummary[], saved?: string | null) {
  return plans.find(plan => plan.profileId === saved && plan.followsPerformance)?.profileId
    ?? plans.find(plan => plan.followsPerformance && plan.canPrepare && plan.status !== 'Unavailable')?.profileId
    ?? plans.find(plan => plan.followsPerformance)?.profileId
    ?? plans[0]?.profileId
}

/** Whether the panel's take and destination are already the saved choice. */
export function choiceIsSaved(choice: ShotVideoChoiceSummary | null | undefined, guide: VideoGuideTakeSummary | null | undefined, destinationId: string | undefined) {
  return Boolean(choice && guide && destinationId
    && choice.renderJobId === guide.renderJobId && choice.contentHash === guide.contentHash && choice.destinationId === destinationId)
}
