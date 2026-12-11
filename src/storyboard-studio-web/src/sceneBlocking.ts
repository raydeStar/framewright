import type { GenerationManifestSummary, ReferenceSummary, SceneBlockingObjectSummary, SceneBlockoutEngineSummary, SceneBlockoutPairSummary, SceneBlockoutRenderPlanSummary, SceneBlockoutStartDraftSummary, SceneShotBindingSummary } from './types'
import { describeCast } from './sceneCast.ts'

const KIND: Record<SceneBlockingObjectSummary['kind'], string> = {
  Person: 'Person', Card: 'Image card', Box: 'Block', Cylinder: 'Cylinder', Sphere: 'Sphere', Plane: 'Floor', Model: 'Library model',
}

const percent = (value: number) => `${Math.round(value * 100)}%`

/** Where an object sits in the still, in the frame percentages the contract uses. */
export function describePlacement(item: SceneBlockingObjectSummary) {
  return `${percent(item.centreAcross)} across, ${percent(item.centreDown)} down, ${percent(item.width)} × ${percent(item.height)} of the frame`
}

/**
 * One line about an object as the still shows it: what it is, how it stands,
 * who it is cast as, and what the frame cuts off. It restates the contract
 * for reading at a glance; the contract text itself is what is sent.
 */
export function describeBlockingObject(item: SceneBlockingObjectSummary, references: readonly ReferenceSummary[]) {
  const parts: string[] = [KIND[item.kind] ?? item.kind]
  if (item.kind === 'Person') {
    if (item.pose) parts.push(item.poseChanges?.length
      ? `custom pose close to ${item.pose.toLowerCase()}, ${item.poseChanges.join(', ')} moved`
      : item.pose.toLowerCase())
    if (item.facing) parts.push(item.pose === 'Prone' ? `head ${headDirection(item.facing)}` : `facing ${item.facing.toLowerCase()}`)
    const cast = describeCast({ shape: 'Person', size: [], identityMode: item.identityMode, characterReferenceId: item.characterReferenceId, wardrobeReferenceId: item.wardrobeReferenceId }, references)
    if (cast) parts.push(cast)
    parts.push(item.fullBody ? 'whole figure' : 'cropped')
  }
  if (item.kind === 'Card') parts.push(item.cardRole === 'Replace' ? 'replaced by its subject' : 'kept as the background plate')
  const edges = item.cropped.filter(edge => edge !== 'camera')
  if (edges.length) parts.push(`cut off at the ${edges.join(' and ')}`)
  if (item.cropped.includes('camera')) parts.push('partly behind the camera')
  if (item.movesDuringShot) parts.push(item.placedAt != null
    ? `moves in the shot (placed where it is at ${item.placedAt.toFixed(2)} s)`
    : 'moves in the shot (described where it was saved)')
  return parts.join(' · ')
}

function headDirection(facing: string) {
  if (facing === 'Front') return 'toward the camera'
  if (facing === 'Back') return 'away from the camera'
  return `toward frame ${facing.slice(facing.lastIndexOf(' ') + 1)}`
}

/** How a scene still is named when choosing among a shot's stills. */
export function describeSceneStill(still: SceneShotBindingSummary) {
  return `${still.sceneName} · version ${still.sceneVersion} · ${still.stillTime.toFixed(2)} s · shot version ${still.shotVersion}`
}

/**
 * What one engine would receive from a scene still: the still, then as many
 * reference images as it has room for, in the order it binds them. The rest
 * travel as words, each with the service's reason.
 */
export function describeEngineLoad(engine: SceneBlockoutEngineSummary) {
  const pictures = engine.references.filter(item => item.willBindVisually).map(item => item.name)
  const room = `room for ${engine.maxReferenceImages}`
  const summary = engine.references.length === 0
    ? `${engine.name} receives the still. This shot has no references.`
    : pictures.length === 0
      ? `${engine.name} receives the still and no reference images (${room}); every reference goes as words.`
      : `${engine.name} receives the still and ${pictures.length} reference image${pictures.length === 1 ? '' : 's'} (${room}): ${pictures.join(', ')}.`
  const textOnly = engine.references.filter(item => !item.willBindVisually).map(item => `${item.name}: ${item.detail}`)
  return { summary, textOnly }
}

/** Says when the still no longer matches its scene; undefined while it does. */
export function describeStillAge(plan: SceneBlockoutRenderPlanSummary) {
  if (plan.currentSceneVersion == null)
    return 'The scene this still came from no longer exists. The still keeps its own saved copy of it, so it can still be rendered.'
  if (plan.currentSceneVersion > plan.sceneVersion)
    return `This still is older than the scene: it shows version ${plan.sceneVersion}, and the scene is now at version ${plan.currentSceneVersion}. Rendering uses the still as it is. To use the changes, render a new still for review first.`
  return undefined
}

/** Identical inputs give back the packet already made, which never runs twice: say what became of it. */
export function describeExistingRender(state: GenerationManifestSummary['state'], engineName: string) {
  switch (state) {
    case 'Prepared': return undefined
    case 'Dispatched': return `This exact render is already running with ${engineName}. Its draft arrives as a new version when it finishes.`
    case 'Completed': return `This exact render already finished with ${engineName}. Its draft is in the version stack.`
    case 'Failed': return `This exact render failed earlier with ${engineName}. Retry it from the jobs list, or choose another engine.`
    case 'Cancelled': return `This exact render was cancelled earlier with ${engineName}. Retry it from the jobs list, or choose another engine.`
  }
}

/** The engine to offer first: the one already chosen if it is still listed, else the first that is ready, else the first. */
export function pickEngine(engines: readonly SceneBlockoutEngineSummary[], chosen?: string) {
  return engines.find(item => item.adapterId === chosen) ?? engines.find(item => item.canDispatch) ?? engines[0]
}

/** One start draft as the end-to-match picker lists it. */
export function describeStartDraft(draft: SceneBlockoutStartDraftSummary) {
  return `Draft v${draft.version} · from the still at ${draft.stillTime.toFixed(2)} s`
}

/** One blockout pair as Generate video lists it. */
export function describeBlockoutPair(pair: SceneBlockoutPairSummary) {
  return `Draft v${pair.startVersion} → v${pair.endVersion} · stills at ${pair.startStillTime.toFixed(2)} s and ${pair.endStillTime.toFixed(2)} s`
}

/**
 * What Use blockout pair fills in: the two drafts as the video's ends and the
 * pair's brief. A start draft that is the shot's current version is offered
 * as the current frame, the way the start picker lists it. It only fills in
 * the form; nothing is saved until the video is prepared.
 */
export function blockoutPairEndpoints(pair: SceneBlockoutPairSummary, candidates: readonly { id: string; isCurrent: boolean }[]) {
  const start = candidates.find(item => item.id === pair.startCandidateId)
  return {
    firstFrameCandidateId: start?.isCurrent ? undefined : pair.startCandidateId,
    lastFrameCandidateId: pair.endCandidateId,
    motionBrief: pair.motionBrief,
  }
}
