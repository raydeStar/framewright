import { useState } from 'react'
import {
  ArrowDown, ArrowUp, Brush, Check, Circle, Copy, Eraser, Eye, EyeOff, Hand, Layers3, Lock,
  Minus, MousePointer2, Pencil, Pipette, Plus, Square, Trash2, Type, Unlock,
} from 'lucide-react'
import { layersOf, strokeLayer, type SketchTool } from '../ink'
import type { SketchContent, SketchInkLayer } from '../types'

const tools = [
  ['select', MousePointer2, 'Select', 'V'], ['pen', Brush, 'Pen', 'B'], ['eraser', Eraser, 'Eraser', 'E'],
  ['line', Minus, 'Line', 'L'], ['rectangle', Square, 'Rectangle', 'R'], ['ellipse', Circle, 'Ellipse', 'O'],
  ['text', Type, 'Text', 'T'], ['sample', Pipette, 'Eyedropper', 'I'], ['hand', Hand, 'Hand', 'H'],
] as const

export function InkTools({ value, change, openKit, kitOpen }: {
  value: SketchTool; change: (next: SketchTool) => void; openKit: () => void; kitOpen: boolean
}) {
  return <div className="ink-tools" role="group" aria-label="Sketch tools">
    {tools.map(([id, Icon, label, key]) =>
      <button key={id} type="button" aria-label={label + ' tool'} aria-pressed={value === id}
        title={label + ' (' + key + ')'} aria-keyshortcuts={key} onClick={() => change(id)}>
        <Icon size={18} /><span>{label}</span><kbd>{key}</kbd>
      </button>)}
    <button type="button" aria-label="Open blocking kit" aria-expanded={kitOpen} title="Add people, props and arrows" onClick={openKit}>
      <Plus size={18} /><span>Blocking kit</span>
    </button>
  </div>
}

export function PaintOptions({ color, setColor, width, setWidth, opacity, setOpacity, pad, tool }: {
  color: string; setColor: (hex: string) => void; width: number; setWidth: (width: number) => void
  opacity: number; setOpacity: (percent: number) => void; pad: boolean; tool: SketchTool
}) {
  const colors = ['#202737', '#f4e4c1', '#e67e5f', '#71c3d4', '#9bb895', '#ecb35f', '#937dcc', '#ffffff']
  return <section className="ink-options" aria-label="Brush settings">
    <label className="ink-picker">Color<input type="color" aria-label="Custom ink color" value={color} onChange={e => setColor(e.target.value)} /><code>{color.toUpperCase()}</code></label>
    <div className="ink-colors">{colors.map(c => <button key={c} aria-label={'Use ' + c + ' ink'} aria-pressed={c === color} style={{ background: c }} onClick={() => setColor(c)} />)}</div>
    <label>Size <output>{width} px</output><input aria-label="Brush size" type="range" min={1} max={64} step={.5} value={width} onChange={e => setWidth(Number(e.target.value))} /></label>
    <label>Opacity <output>{opacity}%</output><input aria-label="Brush opacity" type="range" min={1} max={100} value={opacity} onChange={e => setOpacity(Number(e.target.value))} /></label>
    <p>{tool === 'sample' ? 'Pick a color from the drawing or source.' : tool === 'eraser' ? 'Erase on the active ink layer.' :
      ['line', 'ellipse', 'rectangle'].includes(tool) ? 'Hold Shift to constrain the shape.' :
      tool === 'select' ? 'Move figures and props from the blocking kit.' : tool === 'hand' ? 'Drag to pan. Use Fit to reset.' :
      pad ? 'Use pen pressure to vary line weight.' : 'The light inks become dark lines on exported guides.'}</p>
  </section>
}

function markCount(doc: SketchContent, id: string) {
  const count = doc.strokes.filter(s => strokeLayer(s) === id).length
  return count === 1 ? '1 mark' : count + ' marks'
}

export function InkLayers({ doc, selected, onSelect, commit }: {
  doc: SketchContent; selected: SketchInkLayer; onSelect: (id: string) => void; commit: (next: SketchContent) => void
}) {
  const layers = layersOf(doc)
  const index = layers.indexOf(selected)
  const [name, setName] = useState<string>()
  const change = (id: string, patch: Partial<SketchInkLayer>) =>
    commit({ ...doc, layers: layers.map(l => l.id === id ? { ...l, ...patch } : l) })
  const lift = (step: number) => {
    const list = [...layers]
    list.splice(index, 1)
    list.splice(index + step, 0, selected)
    commit({ ...doc, layers: list })
  }
  const source = doc.strokes.filter(s => strokeLayer(s) === selected.id)
  const limit = layers.length >= 24
  const duplicateLimit = doc.strokes.length + source.length > 1000 ||
    [...doc.strokes, ...source].reduce((n, stroke) => n + stroke.points.length, 0) > 50000
  const add = (copy: boolean) => {
    const id = crypto.randomUUID()
    const list = [...layers]
    list.splice(index + 1, 0, { id, visible: true, locked: false, opacity: copy ? selected.opacity : 100,
      name: copy ? selected.name.slice(0, 55) + ' copy' : 'Layer ' + (layers.length + 1) })
    const clones = copy ? source.map(s => ({ ...s, id: crypto.randomUUID(), brush: s.brush
      ? { ...s.brush, layerId: id } : { layerId: id, erase: false, opacity: 100, canvasWidth: 1000 } })) : []
    commit({ ...doc, layers: list, strokes: [...doc.strokes, ...clones] })
    onSelect(id)
    setName(undefined)
  }
  const remove = () => {
    const list = layers.filter(l => l.id !== selected.id)
    if (!list.length || selected.locked) return
    commit({ ...doc, layers: list, strokes: doc.strokes.filter(s => strokeLayer(s) !== selected.id) })
    onSelect(list[Math.max(0, index - 1)].id)
    setName(undefined)
  }
  const rename = () => {
    if (name?.trim() && name.trim() !== selected.name) change(selected.id, { name: name.trim() })
    setName(undefined)
  }
  return <section className="ink-layers" aria-label="Ink layers">
    <header><Layers3 size={17} /><strong>Ink layers</strong><span>{layers.length} / 24</span>
      <button aria-label="Add ink layer" title="New layer" disabled={limit} onClick={() => add(false)}><Plus /></button>
    </header>
    <label>Layer opacity<input type="range" min="0" max="100" value={selected.opacity} disabled={selected.locked}
      onChange={e => change(selected.id, { opacity: Number(e.target.value) })} /><output>{selected.opacity}%</output></label>
    <div className="layer-list">
      {[...layers].reverse().map(layer => <div key={layer.id} className={layer === selected ? 'is-selected' : ''}>
        <button aria-label={(layer.visible ? 'Hide ' : 'Show ') + layer.name} title={layer.visible ? 'Hide layer' : 'Show layer'} onClick={() => change(layer.id, { visible: !layer.visible })}>{layer.visible ? <Eye /> : <EyeOff />}</button>
        {name !== undefined && layer === selected
          ? <input autoFocus aria-label="Layer name" maxLength={60} value={name} onChange={e => setName(e.target.value)}
              onKeyDown={e => { if (e.key === 'Enter') rename(); if (e.key === 'Escape') setName(undefined) }} />
          : <button className="layer-name" aria-pressed={layer === selected} onDoubleClick={() => { onSelect(layer.id); setName(layer.name) }}
              onClick={() => { onSelect(layer.id); setName(undefined) }} title={layer.name}>
              <strong>{layer.name}</strong><small>{markCount(doc, layer.id)} · {layer.opacity}%</small>
            </button>}
        <button aria-label={(layer.locked ? 'Unlock ' : 'Lock ') + layer.name} title={layer.locked ? 'Unlock layer' : 'Lock layer'} onClick={() => change(layer.id, { locked: !layer.locked })}>{layer.locked ? <Lock /> : <Unlock />}</button>
      </div>)}
    </div>
    <footer>
      <button aria-label="Raise layer" title="Raise layer" disabled={index === layers.length - 1 || selected.locked} onClick={() => lift(1)}><ArrowUp /></button>
      <button aria-label="Lower layer" title="Lower layer" disabled={!index || selected.locked} onClick={() => lift(-1)}><ArrowDown /></button>
      <button aria-label={name === undefined ? 'Rename layer' : 'Apply name'} title="Rename layer" onClick={() => name === undefined ? setName(selected.name) : rename()}>{name === undefined ? <Pencil /> : <Check />}</button>
      <button aria-label="Duplicate layer" title="Duplicate layer" disabled={limit || duplicateLimit} onClick={() => add(true)}><Copy /></button>
      <button aria-label="Delete layer" title="Delete layer" disabled={layers.length === 1 || selected.locked} onClick={remove}><Trash2 /></button>
    </footer>
    {(selected.locked || !selected.visible || !selected.opacity) && <p role="status">{selected.locked ? 'Unlock this layer to paint.' : 'Show this layer and raise opacity to paint.'}</p>}
  </section>
}
