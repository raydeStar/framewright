import type { ShotVideoChoiceSummary, VideoGuideTakeSummary, VideoPlanMediaSummary, VideoPlanSummary, VideoGuideExportSummary, VideoTakeImportSummary, H3PacketDiagnosticsSummary, HostedUploadFileSummary, HostedVideoConsentSummary, HostedVideoTakeSummary } from './types'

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

/** V01a · the first eight characters of a return ID, as the folder's name shows it. */
export function shortReturnId(returnId: string): string {
  return returnId.replace(/-/g, '').slice(0, 8)
}

/** V01a · one line for a returned take: attempt, tool, and what the probe read. */
export function describeReturnedTake(take: VideoTakeImportSummary): string {
  const fps = Number.isInteger(take.framesPerSecond) ? String(take.framesPerSecond) : take.framesPerSecond.toFixed(3)
  return `Attempt ${take.attempt} · ${take.tool} · ${take.width} × ${take.height} · ${take.frameCount} frames at ${fps} fps`
}

/** V01a · what an export holds and where takes go back. */
export function describeExport(item: VideoGuideExportSummary): string {
  const files = item.files.length
  const seconds = item.frameCount / item.framesPerSecond
  return `${files} files · ${item.frameCount} frames (${Number.isInteger(seconds) ? seconds : seconds.toFixed(2)} s) · return ID ${shortReturnId(item.returnId)}`
}

/** V01a · the H3 diagnostics in one line: frames read, and whether every check passed. */
export function describeDiagnostics(report: H3PacketDiagnosticsSummary): string {
  const failed = report.checks.filter(check => !check.passed).map(check => check.name)
  return `H3 reads ${report.framesRead} of ${report.referenceFrames} guide frames · ${failed.length === 0 ? 'every check passed' : `check: ${failed.join(', ')}`}`
}

/** V01b · a byte count as people read it. */
export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}

/** V01b · one uploaded file as the consent list shows it: tag and role, the name it is sent under, which library file, size and hash. */
export function describeUpload(file: HostedUploadFileSummary): { label: string; detail: string } {
  return { label: `${file.tag} · ${file.role}`, detail: `sent as ${file.sentAs} · from ${file.name} · ${formatBytes(file.bytes)} · sha256 ${shortHash(file.sha256)}` }
}

/** V01b · the consent in one line: how many files go where, and about what one attempt costs. */
export function describeConsent(consent: HostedVideoConsentSummary): string {
  const files = `${consent.files.length} ${consent.files.length === 1 ? 'file' : 'files'} (${formatBytes(consent.totalBytes)})`
  return `${files} to ${consent.endpointHost} · about $${(consent.estimatedUsdCents / 100).toFixed(2)} an attempt${consent.pricingDate ? ` (planning assumption, ${consent.pricingDate})` : ''}`
}

/** V01b · a hosted take's status in one line, in Framewright's words and then the provider's. */
export function describeHostedTake(take: HostedVideoTakeSummary): string {
  const own = take.state === 'Completed' ? 'Ready to review · not current · not approved' : take.state === 'Failed' ? 'Failed' : take.state === 'Queued' ? 'Waiting to upload' : `${take.progress}%`
  const remote = take.remoteVideoId ? ` · ${take.provider}: ${take.remoteStatus ?? 'sent'} (${take.remoteVideoId})` : ''
  return `${own}${remote}${take.stale ? ' · the shot changed after it was sent' : ''}`
}
