import { useEffect, useRef, useState } from 'react'
import { ArrowUpRight, Blocks, Film, Headphones, Images } from 'lucide-react'
import { studioApi } from '../api'
import type { OpenTool } from '../studioTools'
import type { AssetSummary } from '../types'
import { useAssetEvents } from './useAssetEvents'

const shelves = [
  ['Image', 'images', 'Images', Images], ['Model', 'models', 'Models', Blocks],
  ['Audio', 'audio', 'Audio', Headphones], ['Video', 'videoLibrary', 'Videos', Film],
] as const

/** Asset-first projects can spend weeks in production before the first shot.
 * Read the same current revisions as the library. Never load a GLB for a tile. */
export default function BoardLibrary({ projectId, open, onTool }: {
  projectId: string; open: (asset: AssetSummary) => void; onTool: OpenTool
}) {
  const [rows, setRows] = useState<AssetSummary[]>([])
  const [revision, setRevision] = useState(0)
  const timer = useRef<number | undefined>(undefined)
  useAssetEvents(projectId, () => {
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => setRevision(n => n + 1), 400)
  })
  useEffect(() => () => window.clearTimeout(timer.current), [projectId])
  useEffect(() => {
    let live = true
    void studioApi.assets().then(assets => {
      if (live) setRows(assets.filter(a => a.projectId === projectId && !a.isArchived && (!a.revisionFamilyId || a.isCurrentRevision))
        .sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt)))
    }).catch(() => { if (live) setRows([]) })
    return () => { live = false }
  }, [projectId, revision])

  if (!rows.length) return null
  const pictures = rows.filter(asset => asset.kind === 'Image').slice(0, 4)
  return <section className="board-shelf" aria-label="Project library">
    <header>
      <h2>{pictures.length ? 'Recent images' : 'Project library'}</h2>
      <div>{shelves.map(([kind, action, title, Icon]) => {
        const count = rows.filter(asset => asset.kind === kind).length
        return count > 0 && <button key={kind} className="secondary compact" onClick={() => onTool(action)}>
          <Icon size={15} />{title} <span>{count}</span>
        </button>
      })}</div>
    </header>
    <div>{pictures.map(asset => <button key={asset.id} onClick={() => open(asset)} title={asset.displayName}>
      <img src={asset.contentUrl} loading="lazy" alt="" />
      <strong>{asset.displayName}</strong><small>v{asset.revisionNumber ?? 1}</small><ArrowUpRight size={15} />
    </button>)}</div>
  </section>
}
