import type { BlockoutMotionPlanSummary } from './types'

/** The engine that follows a blockout take. It makes nothing else. */
export const BLOCKOUT_MOTION_ADAPTER = 'comfyui-h3-blockout-motion'

/** An engine as the server describes it. V01b · a hosted destination says so itself: it too follows only a blockout take. */
interface EngineFacts { id: string; hosted?: boolean }

/** Engines that only follow a blockout take, never offered for ordinary endpoint video: H3 follow, and every hosted destination. */
const followsOnly = (item: EngineFacts) => item.id === BLOCKOUT_MOTION_ADAPTER || item.hosted === true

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
export function videoEngines<T extends EngineFacts>(adapters: readonly T[], following: boolean): T[] {
  return adapters.filter(item => followsOnly(item) === following)
}

/** Whether Follow the blockout take has anywhere to go: H3 switched on, or a hosted destination switched on with its key. */
export function offersFollow(adapters: readonly (EngineFacts & { state: string; canDispatch: boolean })[]) {
  return adapters.some(item => (item.id === BLOCKOUT_MOTION_ADAPTER && item.state !== 'Protected') || (item.hosted === true && item.canDispatch))
}

/** The ids of the hosted destinations among the engines. */
export function hostedEngineIds(adapters: readonly EngineFacts[]): string[] {
  return adapters.filter(item => item.hosted === true).map(item => item.id)
}

/** Video takes the shot lists as its own: a hosted take is reviewed beside the shot, never as its current video. */
export function shotVideoTakes<T extends { adapterId?: string | null }>(jobs: readonly T[], hostedIds: readonly string[]): T[] {
  return jobs.filter(job => !job.adapterId || !hostedIds.includes(job.adapterId))
}
