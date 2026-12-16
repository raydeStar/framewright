import type { SketchContent, SketchInkLayer, SketchPoint, SketchStroke } from './types'

export type SketchTool = 'select' | 'pen' | 'eraser' | 'line' | 'rectangle' | 'ellipse' | 'text' | 'hand' | 'sample'
export const baseLayer: SketchInkLayer = { id: 'ink', name: 'Ink', opacity: 100, visible: true, locked: false }
export const layersOf = (doc: SketchContent) => doc.layers?.length ? doc.layers : [baseLayer]
export const strokeLayer = (stroke: SketchStroke) => stroke.brush?.layerId ?? baseLayer.id

/** Store shapes as ordinary strokes. New and old documents share one painter. */
export function shapePoints(tool: SketchTool, a: SketchPoint, b: SketchPoint, ratio: number, constrain: boolean): SketchPoint[] {
  let dx = (b.x - a.x) * ratio
  let dy = b.y - a.y
  if (constrain) {
    if (tool === 'line') {
      const angle = Math.round(Math.atan2(dy, dx) * 4 / Math.PI) * Math.PI / 4
      const length = Math.hypot(dx, dy)
      dx = Math.cos(angle) * length
      dy = Math.sin(angle) * length
    } else {
      const length = Math.max(Math.abs(dx), Math.abs(dy))
      dx = Math.sign(dx || 1) * length
      dy = Math.sign(dy || 1) * length
    }
  }
  const x = Math.min(1, Math.max(0, a.x + dx / ratio))
  const y = Math.min(1, Math.max(0, a.y + dy))
  const point = (px: number, py: number): SketchPoint => ({ x: Math.min(1, Math.max(0, px)), y: Math.min(1, Math.max(0, py)), pressure: a.pressure })
  if (tool === 'rectangle') return [a, point(x, a.y), point(x, y), point(a.x, y), a]
  if (tool === 'ellipse') {
    const points = Array.from({ length: 96 }, (_, i) => {
      const angle = i * Math.PI / 48
      return point(a.x + (x - a.x) * (.5 + Math.cos(angle) / 2), a.y + (y - a.y) * (.5 + Math.sin(angle) / 2))
    })
    return [...points, points[0]]
  }
  return [a, point(x, y)]
}

function buffer(canvas: HTMLCanvasElement, size: HTMLCanvasElement) {
  if (canvas.width !== size.width) canvas.width = size.width
  if (canvas.height !== size.height) canvas.height = size.height
  const ctx = canvas.getContext('2d')!
  ctx.clearRect(0, 0, canvas.width, canvas.height)
  return ctx
}

function mark(ctx: CanvasRenderingContext2D, stroke: SketchStroke, legacyScale: number) {
  const { width, height } = ctx.canvas
  const size = stroke.brush ? stroke.width * width / stroke.brush.canvasWidth : stroke.width * legacyScale
  const thickness = (point: SketchPoint) => Math.max(.5, size * (.55 + point.pressure * .75))
  ctx.strokeStyle = stroke.color
  ctx.lineCap = 'round'
  ctx.lineJoin = 'round'
  const first = stroke.points[0]
  if (!first) return
  ctx.lineWidth = thickness(first)
  ctx.beginPath()
  // A tap has no path length. Both drawing and erasing need a real footprint.
  if (stroke.points.length === 1) {
    ctx.fillStyle = stroke.color
    ctx.arc(first.x * width, first.y * height, ctx.lineWidth / 2, 0, Math.PI * 2)
    ctx.fill()
    return
  }
  ctx.moveTo(first.x * width, first.y * height)
  for (let i = 1; i < stroke.points.length; i++) {
    const p = stroke.points[i]
    const weight = thickness(p)
    if (Math.abs(ctx.lineWidth - weight) > .1) {
      ctx.stroke()
      ctx.lineWidth = weight
      ctx.beginPath()
      const prev = stroke.points[i - 1]
      ctx.moveTo(prev.x * width, prev.y * height)
    }
    ctx.lineTo(p.x * width, p.y * height)
  }
  ctx.stroke()
}

/** Each eraser only takes ink from its own sheet. Composite the whole mark
 * once so a slow brush doesn't get darker with every pointer sample. */
export function createInkPainter() {
  const sheet = document.createElement('canvas')
  const stamp = document.createElement('canvas')
  return (canvas: HTMLCanvasElement, doc: SketchContent, legacyScale: number) => {
    const output = buffer(canvas, canvas)
    for (const layer of layersOf(doc)) {
      if (!layer.visible || !layer.opacity) continue
      const ink = buffer(sheet, canvas)
      for (const stroke of doc.strokes) {
        if (strokeLayer(stroke) !== layer.id) continue
        if (!stroke.brush?.erase && (stroke.brush?.opacity ?? 100) === 100) {
          mark(ink, stroke, legacyScale)
          continue
        }
        mark(buffer(stamp, canvas), stroke, legacyScale)
        ink.save()
        ink.globalCompositeOperation = stroke.brush?.erase ? 'destination-out' : 'source-over'
        ink.globalAlpha = (stroke.brush?.opacity ?? 100) / 100
        ink.drawImage(stamp, 0, 0)
        ink.restore()
      }
      output.save()
      output.globalAlpha = layer.opacity / 100
      output.drawImage(sheet, 0, 0)
      output.restore()
    }
  }
}
