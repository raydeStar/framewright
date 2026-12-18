import type { BlockoutMotionPlanSummary } from './types'

/** The engine that follows a blockout take. It makes nothing else. */
export const BLOCKOUT_MOTION_ADAPTER = 'comfyui-h3-blockout-motion'

/** V01b · the hosted engine that edits a blockout take's performance. It too makes nothing else. */
export const MUSE_VIDEO_ADAPTER = 'meta-muse-video-2'

/** Engines that only follow a blockout take: never offered for ordinary endpoint video. */
const FOLLOW_ONLY_ENGINES = [BLOCKOUT_MOTION_ADAPTER, MUSE_VIDEO_ADAPTER]

/** H3 reads a reference video as 24 frames a second. */
const H3_FRAMES_PER_SECOND = 24

const seconds = (value: number) => `${Number(value.toFixed(2))} s`

/**
 * The take in one line: its length as rendered, the 24 fps copy when there is
 * one, and how much of it H3 follows, which can be less than the take.
 */
export function describeBlockoutTake(plan: BlockoutMotionPlanSummary) {
  const take = plan.take
  if (!take) return undefined
  const rendered = `${take.frameCount} frames at ${take.framesPerSecond} fps · ${seconds(take.seconds)}`
  const copy = plan.reencode ? ` · re-encoded to ${plan.referenceFrames} frames at ${H3_FRAMES_PER_SECOND} fps` : ''
  if (plan.framesRead <= 0) return rendered + copy
  return `${rendered}${copy} · H3 follows its first ${plan.framesRead} frames (${seconds(plan.framesRead / H3_FRAMES_PER_SECOND)})`
}

/**
 * The engines Generate video lists: only the follow-motion engines while the
 * video follows the blockout take, and never those engines otherwise.
 */
export function videoEngines<T extends { id: string }>(adapters: readonly T[], following: boolean): T[] {
  return adapters.filter(item => FOLLOW_ONLY_ENGINES.includes(item.id) === following)
}

/** Whether Follow the blockout take has anywhere to go: H3 switched on, or Muse switched on with a key. */
export function offersFollow(adapters: readonly { id: string; state: string; canDispatch: boolean }[]) {
  return adapters.some(item => (item.id === BLOCKOUT_MOTION_ADAPTER && item.state !== 'Protected') || (item.id === MUSE_VIDEO_ADAPTER && item.canDispatch))
}

/** Video takes the shot lists as its own: a Muse take is reviewed beside the shot, never as its current video. */
export function shotVideoTakes<T extends { adapterId?: string | null }>(jobs: readonly T[]): T[] {
  return jobs.filter(job => job.adapterId !== MUSE_VIDEO_ADAPTER)
}
