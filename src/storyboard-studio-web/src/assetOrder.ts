import type { AssetSort } from './routes'
import type { AssetSummary } from './types'

/**
 * The order of the library's cards. A card stands for a whole revision stack
 * (it shows the current revision), so "newest" means the stack that was last
 * given a revision: a model that has just had one added rises to the top,
 * whether or not that revision has been made current yet. Presentation only.
 */

/** The stack an asset belongs to; a lone asset is a stack of its own. */
export const stackOf = (asset: AssetSummary) => asset.revisionFamilyId ?? asset.id

/** The revision in a stack that was made last. */
export interface NewestRevision {
  assetId: string
  createdAt: string
  revisionNumber: number
}

const later = (a: string, b: string) => Date.parse(a) > Date.parse(b)

/**
 * Each stack's newest revision, from the whole library (earlier revisions
 * included). An archived revision was set aside, so it does not count as the
 * stack's latest work.
 */
export function newestRevisions(assets: AssetSummary[]): Map<string, NewestRevision> {
  const newest = new Map<string, NewestRevision>()
  for (const asset of assets) {
    if (asset.isArchived) continue
    const known = newest.get(stackOf(asset))
    if (!known || later(asset.createdAt, known.createdAt))
      newest.set(stackOf(asset), { assetId: asset.id, createdAt: asset.createdAt, revisionNumber: asset.revisionNumber ?? 1 })
  }
  return newest
}

/** A card's newest revision: its stack's, or the card itself when nothing in the stack is newer (or it is archived). */
export function newestRevisionOf(asset: AssetSummary, newest: Map<string, NewestRevision>): NewestRevision {
  const own = { assetId: asset.id, createdAt: asset.createdAt, revisionNumber: asset.revisionNumber ?? 1 }
  const stack = newest.get(stackOf(asset))
  return stack && later(stack.createdAt, own.createdAt) ? stack : own
}

/** The cards in the order the sort asks for. Newest: by newest revision, newest first. */
export function sortLibrary(cards: AssetSummary[], sort: AssetSort, newest: Map<string, NewestRevision>): AssetSummary[] {
  if (sort === 'name') return [...cards].sort((a, b) => a.displayName.localeCompare(b.displayName))
  if (sort === 'type') return [...cards].sort((a, b) => a.kind.localeCompare(b.kind) || a.displayName.localeCompare(b.displayName))
  const made = new Map(cards.map(card => [card.id, Date.parse(newestRevisionOf(card, newest).createdAt)]))
  return [...cards].sort((a, b) => made.get(b.id)! - made.get(a.id)! || Date.parse(b.createdAt) - Date.parse(a.createdAt) || a.id.localeCompare(b.id))
}
