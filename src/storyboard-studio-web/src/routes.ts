import type { ReviewFilter } from './assetReview'
import type { Workspace } from './types'

/**
 * Where the page is, in its address, so a refresh lands back in the same
 * place: /assets/models, an asset of its own (/assets/models/<id>), quick
 * review (/assets/models/review), and the library's filter, sort and search
 * as ?review=&sort=&q=. The server answers any such path with the app, which
 * reads it back here. Back and Forward read it back the same way. A character
 * being rigged or animated has an address of its own, /animate/<asset id>.
 */

export type AssetView = 'all' | 'images' | 'audio' | 'video' | 'models' | 'authorities' | 'archived' | `collection:${string}`
export type AssetSort = 'newest' | 'name' | 'type'

export interface AssetRoute {
  view: AssetView
  assetId?: string
  reviewing?: boolean
  review: ReviewFilter
  sort: AssetSort
  query: string
}

export interface AppRoute {
  workspace: Workspace
  shotId?: string
  authorityId?: string
  characterId?: string
  assets?: AssetRoute
}

const VIEWS = ['images', 'audio', 'video', 'models', 'authorities', 'archived'] as const
const PLAIN_WORKSPACES: Workspace[] = ['board', 'sounds', 'world', 'animate', 'scene', 'sequence']
const SHOT_WORKSPACES: Workspace[] = ['shot', 'review']
const REVIEWS: ReviewFilter[] = ['all', 'Pending', 'Approved', 'ChangesRequested']
const SORTS: AssetSort[] = ['newest', 'name', 'type']
const ID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
// A reference is named by a slug of its name (sky-lantern, sky-lantern-2).
const REFERENCE_ID = /^[a-z0-9][a-z0-9_-]{0,159}$/i

export const DEFAULT_ASSET_ROUTE: AssetRoute = { view: 'all', review: 'all', sort: 'newest', query: '' }

export function parseRoute(pathname: string, search: string): AppRoute {
  const parts = pathname.split('/').filter(Boolean).map(part => { try { return decodeURIComponent(part) } catch { return part } })
  const [first, ...rest] = parts
  if (first === 'assets') return { workspace: 'assets', assets: parseAssets(rest, new URLSearchParams(search)) }
  if (first && SHOT_WORKSPACES.includes(first as Workspace) && rest[0] && ID.test(rest[0])) return { workspace: first as Workspace, shotId: rest[0] }
  if (first === 'authority' && rest[0] && REFERENCE_ID.test(rest[0])) return { workspace: 'authority', authorityId: rest[0] }
  if (first === 'animate' && rest[0] && ID.test(rest[0])) return { workspace: 'animate', characterId: rest[0] }
  if (first && PLAIN_WORKSPACES.includes(first as Workspace)) return { workspace: first as Workspace }
  return { workspace: 'board' }
}

function parseAssets(parts: string[], query: URLSearchParams): AssetRoute {
  let view: AssetView = 'all'
  let at = 0
  if ((VIEWS as readonly string[]).includes(parts[0])) { view = parts[0] as AssetView; at = 1 }
  else if (parts[0] === 'collection' && parts[1]) { view = `collection:${parts[1]}`; at = 2 }
  const next = parts[at]
  const review = query.get('review') as ReviewFilter | null
  const sort = query.get('sort') as AssetSort | null
  return {
    view,
    assetId: next && ID.test(next) ? next : undefined,
    reviewing: next === 'review' || undefined,
    review: review && REVIEWS.includes(review) ? review : 'all',
    sort: sort && SORTS.includes(sort) ? sort : 'newest',
    query: query.get('q') ?? '',
  }
}

export function formatAssetRoute(route: AssetRoute): string {
  const view = route.view === 'all' ? ''
    : route.view.startsWith('collection:') ? `/collection/${encodeURIComponent(route.view.slice('collection:'.length))}`
    : `/${route.view}`
  const tail = route.reviewing ? '/review' : route.assetId ? `/${route.assetId}` : ''
  const query = new URLSearchParams()
  if (route.review !== 'all') query.set('review', route.review)
  if (route.sort !== 'newest') query.set('sort', route.sort)
  if (route.query) query.set('q', route.query)
  const search = query.toString()
  return `/assets${view}${tail}${search ? `?${search}` : ''}`
}

/** The address of a workspace other than the asset library, which keeps its own. */
export function formatWorkspaceRoute(workspace: Workspace, shotId?: string, authorityId?: string, characterId?: string): string {
  if (workspace === 'animate' && characterId) return `/animate/${characterId}`
  if (SHOT_WORKSPACES.includes(workspace) && shotId) return `/${workspace}/${shotId}`
  if (workspace === 'authority' && authorityId) return `/authority/${encodeURIComponent(authorityId)}`
  if (workspace === 'board' || !PLAIN_WORKSPACES.includes(workspace)) return '/'
  return `/${workspace}`
}

/** The library's place as the current address describes it, or the default when the address is elsewhere. */
export function currentAssetRoute(): AssetRoute {
  if (typeof window === 'undefined') return DEFAULT_ASSET_ROUTE
  return parseRoute(window.location.pathname, window.location.search).assets ?? DEFAULT_ASSET_ROUTE
}

/**
 * What writing a new address means for Back. Another workspace, shot or
 * reference is somewhere the artist went, so it is a step of its own. A view,
 * filter, search or open asset inside the library describes the same place
 * more closely, and so does tidying the address the studio opened on: those
 * replace the address, and Back skips past them to the place before.
 */
export function addressChange(from: string, to: string): 'none' | 'replace' | 'push' {
  if (from === to) return 'none'
  const before = parseAddress(from)
  const after = parseAddress(to)
  const samePlace = before.workspace === after.workspace && before.shotId === after.shotId && before.authorityId === after.authorityId && before.characterId === after.characterId
  return samePlace ? 'replace' : 'push'
}

function parseAddress(address: string): AppRoute {
  const at = address.indexOf('?')
  return at < 0 ? parseRoute(address, '') : parseRoute(address.slice(0, at), address.slice(at))
}

/** Writes the address without reloading, as a step of its own only when it names another place. */
export function showRoute(path: string) {
  if (typeof window === 'undefined') return
  const change = addressChange(window.location.pathname + window.location.search, path)
  if (change === 'push') window.history.pushState(null, '', path)
  else if (change === 'replace') window.history.replaceState(window.history.state, '', path)
}
