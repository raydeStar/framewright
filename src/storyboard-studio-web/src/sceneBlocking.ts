import type { ReferenceSummary, SceneBlockingObjectSummary, SceneShotBindingSummary } from './types'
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
    if (item.pose) parts.push(item.pose.toLowerCase())
    if (item.facing) parts.push(item.pose === 'Prone' ? `head ${headDirection(item.facing)}` : `facing ${item.facing.toLowerCase()}`)
    const cast = describeCast({ shape: 'Person', size: [], identityMode: item.identityMode, characterReferenceId: item.characterReferenceId, wardrobeReferenceId: item.wardrobeReferenceId }, references)
    if (cast) parts.push(cast)
    parts.push(item.fullBody ? 'whole figure' : 'cropped')
  }
  if (item.kind === 'Card') parts.push(item.cardRole === 'Replace' ? 'replaced by its subject' : 'kept as the background plate')
  const edges = item.cropped.filter(edge => edge !== 'camera')
  if (edges.length) parts.push(`cut off at the ${edges.join(' and ')}`)
  if (item.cropped.includes('camera')) parts.push('partly behind the camera')
  if (item.movesDuringShot) parts.push('moves in the shot (described where it was saved)')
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
