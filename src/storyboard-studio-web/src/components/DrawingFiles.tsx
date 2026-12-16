import { useState } from 'react'
import { ArrowRight, FilePlus2, X } from 'lucide-react'
import { drawingDraft, localDrawings } from '../drawingFiles'
import type { AssetGenerationDraft } from '../types'
import Dialog from './Dialog'

const sizes = [
  ['Landscape', '1920 × 1080', 16 / 9],
  ['Portrait', '1080 × 1920', 9 / 16],
  ['Square', '1920 × 1920', 1],
  ['Cinema', '1920 × 804', 1920 / 804],
] as const

export default function DrawingFiles({ project, current, onSwitch, onClose }: {
  project: string; current: string; onSwitch: (draft: AssetGenerationDraft) => void; onClose: () => void
}) {
  const [files] = useState(() => localDrawings(project))
  const [name, setName] = useState('')
  const [size, setSize] = useState(0)
  return <Dialog className="toolbox" labelledBy="draw-title" onClose={onClose} initialFocus="input">
    <section className="toolbox-card drawing-files">
      <header>
        <div><p className="eyebrow">In this browser</p><h2 id="draw-title">Project drawings</h2></div>
        <button aria-label="Close drawings" onClick={onClose}><X /></button>
      </header>
      <form onSubmit={event => {
        event.preventDefault()
        onSwitch(drawingDraft(project, { aspect: sizes[size][2], name: name.trim() || 'Drawing ' + (files.length + 1) }))
      }}>
        <label className="drawing-name">New drawing name<input maxLength={96} value={name} placeholder="Untitled drawing" onChange={e => setName(e.target.value)} /></label>
        <div role="group" aria-label="Canvas size">{sizes.map(([label, pixels, aspect], i) =>
          <button type="button" key={label} aria-pressed={size === i} onClick={() => setSize(i)}>
            <i style={{ width: 32 * Math.min(1, aspect), height: 32 / Math.max(1, aspect) }} />
            <strong>{label}</strong><small>{pixels}</small>
          </button>)}</div>
        <button className="primary" type="submit"><FilePlus2 size={15} />New drawing</button>
      </form>
      <div className="drawing-sheets" role="group" aria-label="Saved drawings">
        {files.map(({ id, info }) => <button key={id} aria-current={current === id ? 'true' : undefined}
          onClick={() => current === id ? onClose() : onSwitch(drawingDraft(project, { id }))}>
          <span>{info.assetName || 'Untitled drawing'}</span><small>{current === id ? 'Open' : info.underlayAssetId ? 'Over image' : 'Canvas'}</small><ArrowRight size={15} />
        </button>)}
      </div>
      <p>Editable layers stay on this device in this browser. Save a PNG to Assets to use it elsewhere in the project.</p>
    </section>
  </Dialog>
}
