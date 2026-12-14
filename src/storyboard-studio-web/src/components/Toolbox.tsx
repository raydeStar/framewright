import { useEffect, useRef, useState } from 'react'
import { ArrowLeft, ChevronRight, ImagePlus, LayoutGrid, LoaderCircle, Search, Upload, X } from 'lucide-react'
import { studioApi } from '../api'
import type { AssetSummary } from '../types'
import { matchesTool, studioTools, type OpenTool, type PictureTool, type ToolId } from '../studioTools'
import Dialog from './Dialog'

const shortcuts: ToolId[] = ['image', 'video', 'model', 'draw', 'music']
export function BoardShortcuts({ onTool, onMore }: { onTool: OpenTool; onMore: () => void }) {
  return <div className="board-shortcuts" role="group" aria-label="Start creating">
    {shortcuts.map(id => {
      const tool = studioTools.find(entry => entry.id === id)!
      return <button key={id} onClick={() => onTool(id)} title={tool.detail}>
        <tool.icon size={19} /><span>{tool.label}</span>
      </button>
    })}
    <button onClick={onMore}><LayoutGrid size={17} /><span>All tools</span></button>
  </div>
}

type Props = {
  start: 'all' | 'updates' | PictureTool
  projectId: string
  hasShots: boolean
  onClose: () => void
  onTool: OpenTool
}

export default function Toolbox({ start, projectId, hasShots, onClose, onTool }: Props) {
  const [source, setSource] = useState<PictureTool | undefined>(start === 'all' || start === 'updates' ? undefined : start)
  const [filter, setFilter] = useState(start === 'updates' ? 'New & updated' : 'All tools')
  const [query, setQuery] = useState('')
  const [uploading, setUploading] = useState(false)
  const current = studioTools.find(tool => tool.id === source)
  const results = studioTools.filter(tool =>
    (filter === 'All tools' || tool.group === filter || (filter === 'New & updated' && 'fresh' in tool)) && matchesTool(tool, query))
  const open = (tool: typeof studioTools[number]) => {
    if (!hasShots && (tool.id === 'voice' || tool.id === 'export')) return
    if ('source' in tool) setSource(tool.id)
    else onTool(tool.id)
  }
  return <Dialog className="toolbox" labelledBy="toolbox-title" onClose={onClose} initialFocus={source ? undefined : 'input[type="search"]'}>
    <section className="toolbox-card">
    <header>
      {current && <button disabled={uploading} aria-label="Back to all tools" onClick={() => { setSource(undefined); setFilter('All tools'); setQuery('') }}><ArrowLeft /></button>}
      <div><p className="eyebrow">{current ? 'Choose a source' : 'Framewright'}</p><h2 id="toolbox-title">{current?.label ?? 'Create & explore'}</h2></div>
      <button aria-label="Close tools" onClick={onClose}><X /></button>
    </header>
    {source ? <PicturePicker key={source} tool={source} projectId={projectId} onTool={onTool} busy={uploading} setBusy={setUploading} /> : <>
      <label className="tool-search"><Search size={17} /><input type="search" aria-label="Search tools" placeholder="Find a tool or task" value={query} onChange={e => setQuery(e.target.value)}
        onKeyDown={event => { if (event.key === 'Enter' && query.trim() && results.length === 1 && !event.nativeEvent.isComposing) open(results[0]) }} /></label>
      <div role="group" aria-label="Tool groups" className="tool-groups">{['All tools', 'Picture', 'Sound', 'Production', 'New & updated'].map(item =>
        <button key={item} aria-pressed={item === filter} onClick={() => setFilter(item)}>{item}</button>)}</div>
      <div className="tool-list" key={filter}>
        {filter === 'New & updated' && !query && <p className="tool-update-note">Open a recent addition here. You can also find these tools in their usual categories.</p>}
        {results.map(tool => {
          const needsShot = !hasShots && (tool.id === 'voice' || tool.id === 'export')
          return <button key={tool.id} className="tool-tile" disabled={needsShot} onClick={() => open(tool)}>
            <tool.icon size={21} /><span><strong>{tool.label}</strong><small>{needsShot ? 'Add a shot to the sequence first' : tool.detail}</small></span><ChevronRight size={16} />
          </button>
        })}
        {results.length === 0 && <p>No matching tools. <button type="button" className="secondary" onClick={() => { setQuery(''); setFilter('All tools') }}>Show everything</button></p>}
      </div>
    </>}
    </section>
  </Dialog>
}

const hints: Record<PictureTool, string> = {
  video: 'Choose the first frame. You’ll add a shot, then set motion and quality before rendering.',
  model: 'Choose one view of a complete subject. Check scale and detail before starting the compiler.',
  cut: 'Choose the revision to cut out. The original stays in its stack.',
  angle: 'Choose the source revision, then set up the camera for a shot.',
  over: 'Choose a picture to trace or paint over. Save the drawing as a separate image.',
}

function PicturePicker({ tool, projectId, onTool, busy, setBusy }: {
  tool: PictureTool; projectId: string; onTool: OpenTool; busy: boolean; setBusy: (busy: boolean) => void
}) {
  const [items, setItems] = useState<AssetSummary[]>()
  const [query, setQuery] = useState('')
  const [error, setError] = useState('')
  const [retry, setRetry] = useState(0)
  const file = useRef<HTMLInputElement>(null)
  const live = useRef(false)
  useEffect(() => {
    let cancelled = false
    live.current = true
    void studioApi.assets().then(rows => {
      if (!cancelled) setItems(rows.filter(a => a.projectId === projectId && a.kind === 'Image' && !a.isArchived && (!a.revisionFamilyId || a.isCurrentRevision)))
    }).catch(() => { if (!cancelled) setError('Could not load the image library.') })
    return () => { cancelled = true; live.current = false }
  }, [projectId, retry])
  const upload = async (input?: File) => {
    if (!input || busy) return
    setError('')
    if (!['image/png', 'image/jpeg'].includes(input.type)) { setError('Choose a PNG or JPEG image.'); return }
    setBusy(true)
    try {
      const result = await studioApi.uploadImage(input, input.name)
      if (!live.current) return
      if (result.projectId !== projectId || result.isArchived || result.kind !== 'Image') throw new Error('This image is unavailable in the active project. Check Archived in Assets.')
      onTool(tool, result)
    } catch (reason) {
      if (live.current) setError(reason instanceof Error ? reason.message : 'Could not import that image.')
    } finally { if (live.current) setBusy(false) }
  }
  const matches = items?.filter(item => [item.displayName, ...item.tags].join(' ').toLowerCase().includes(query.toLowerCase().trim()))
  return <div className="picture-picker">
    <p>{hints[tool]}</p>
    <div className="picture-source-actions">
      <label className="tool-search"><Search size={17} /><input type="search" aria-label="Search source images" placeholder="Search images and tags" value={query} onChange={e => setQuery(e.target.value)} /></label>
      <input hidden type="file" aria-label="Import source picture" ref={file} accept="image/jpeg,image/png" onChange={event => { void upload(event.target.files?.[0]); event.target.value = '' }} />
      <button disabled={busy} className="primary" onClick={() => file.current?.click()}>{busy ? <LoaderCircle className="spin" /> : <Upload />}Import image</button>
    </div>
    {error && <p role="alert">{error} {!items && <button className="secondary" onClick={() => { setError(''); setRetry(value => value + 1) }}>Retry</button>}</p>}
    {matches?.length ? <div className="picture-source-grid">{matches.map(a =>
      <button key={a.id} disabled={busy} onClick={() => onTool(tool, a)}>
        <img loading="lazy" src={a.contentUrl} alt="" /><strong>{a.displayName}</strong><small>v{a.revisionNumber ?? 1} · {a.width} × {a.height}</small>
      </button>)}</div> : matches ? <div className="picture-empty"><ImagePlus /><strong>{items?.length ? 'No images match this search' : 'Bring in your first picture'}</strong><p>Import a PNG or JPEG into this project, or start a drawing.</p>
        <button disabled={busy} className="secondary" onClick={() => onTool('draw')}>Open drawing pad</button>
      </div> : !error && <p role="status">Opening images…</p>}
  </div>
}
