import { useCallback, useEffect, useLayoutEffect, useRef, useState, type PointerEvent, type RefObject } from 'react'
import { createInkPainter, shapePoints, type SketchTool } from '../ink'
import type { SketchContent, SketchInkLayer, SketchPoint, SketchStroke } from '../types'

export function useInkCanvas({ doc, layer, commit, width, opacity, color, tool, onSample, canEdit, canvasRef, report }: {
  doc: SketchContent; layer: SketchInkLayer; commit: (next: SketchContent) => void
  width: number; opacity: number; color: string; tool: SketchTool
  onSample: (color: string) => void; canEdit: boolean
  canvasRef: RefObject<HTMLCanvasElement | null>; report: (message: string) => void
}) {
  const [paint] = useState(createInkPainter)
  const [view, setView] = useState({ x: 0, y: 0, zoom: 1 })
  const [space, setSpace] = useState(false)
  const pan = useRef<{ id: number; x: number; y: number } | undefined>(undefined)
  const drawing = useRef<{ id: number; mode: SketchTool; start: SketchPoint; mark: SketchStroke } | undefined>(undefined)
  const fit = useCallback(() => setView({ x: 0, y: 0, zoom: 1 }), [])
  const zoomBy = useCallback((scale: number) => setView(v => {
    const zoom = Math.max(.25, Math.min(8, v.zoom * scale))
    return { zoom, x: v.x * zoom / v.zoom, y: v.y * zoom / v.zoom }
  }), [])
  const redraw = useCallback(() => {
    const canvas = canvasRef.current
    if (!canvas) return
    const scale = window.devicePixelRatio || 1
    const w = Math.max(1, Math.round(canvas.clientWidth * scale))
    const h = Math.max(1, Math.round(canvas.clientHeight * scale))
    if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h }
    const current = drawing.current?.mark
    paint(canvas, current ? { ...doc, strokes: [...doc.strokes, current] } : doc, scale)
  }, [canvasRef, doc, paint])
  useLayoutEffect(() => { drawing.current = undefined; redraw() }, [redraw, tool])
  useLayoutEffect(() => {
    const canvas = canvasRef.current
    if (!canvas) return
    const observer = new ResizeObserver(redraw)
    observer.observe(canvas)
    return () => observer.disconnect()
  }, [canvasRef, redraw])
  useEffect(() => {
    const start = (e: KeyboardEvent) => {
      if (document.querySelector('dialog[open]') || (e.target as HTMLElement)?.closest('input,textarea,select,[contenteditable]')) return
      if (e.key === ' ' && !(e.target as HTMLElement)?.closest('button')) { e.preventDefault(); setSpace(true) }
      if (e.key === '0' && !e.ctrlKey && !e.metaKey) fit()
    }
    const stop = (e?: KeyboardEvent) => { if (!e || e.key === ' ') setSpace(false) }
    const blur = () => { stop(); drawing.current = undefined; pan.current = undefined; redraw() }
    window.addEventListener('keydown', start)
    window.addEventListener('keyup', stop)
    window.addEventListener('blur', blur)
    return () => {
      window.removeEventListener('keydown', start)
      window.removeEventListener('keyup', stop)
      window.removeEventListener('blur', blur)
    }
  }, [fit, redraw])
  const pointFromEvent = (event: { clientX: number; clientY: number; pressure?: number; pointerType?: string }): SketchPoint => {
    const rect = canvasRef.current!.getBoundingClientRect()
    return { x: Math.min(1, Math.max(0, (event.clientX - rect.left) / rect.width)),
      y: Math.min(1, Math.max(0, (event.clientY - rect.top) / rect.height)),
      pressure: event.pointerType === 'pen' && event.pressure ? event.pressure : .6 }
  }
  const sample = (canvas: HTMLCanvasElement, p: SketchPoint) => {
    const pixel = document.createElement('canvas')
    pixel.width = pixel.height = 1
    const ctx = pixel.getContext('2d')!
    ctx.fillStyle = getComputedStyle(canvas.parentElement!).backgroundColor
    ctx.fillRect(0, 0, 1, 1)
    const img = canvas.parentElement?.querySelector('img')
    if (img && img.naturalWidth > 0) {
      const ratio = Math.min(canvas.width / img.naturalWidth, canvas.height / img.naturalHeight)
      const x = img.naturalWidth / 2 + (p.x - .5) * canvas.width / ratio
      const y = img.naturalHeight / 2 + (p.y - .5) * canvas.height / ratio
      ctx.drawImage(img, Math.floor(x), Math.floor(y), 1, 1, 0, 0, 1, 1)
    }
    ctx.drawImage(canvas, Math.min(canvas.width - 1, Math.floor(p.x * canvas.width)), Math.min(canvas.height - 1, Math.floor(p.y * canvas.height)), 1, 1, 0, 0, 1, 1)
    onSample('#' + Array.from(ctx.getImageData(0, 0, 1, 1).data.slice(0, 3), n => n.toString(16).padStart(2, '0')).join(''))
  }
  const pointerDown = (event: PointerEvent<HTMLCanvasElement>) => {
    if (!canEdit || pan.current || drawing.current || !event.isPrimary || event.button === 2) return
    const canvas = event.currentTarget
    if (space || tool === 'hand' || event.button === 1) {
      canvas.setPointerCapture(event.pointerId)
      pan.current = { id: event.pointerId, x: event.clientX - view.x, y: event.clientY - view.y }
      return
    }
    const start = pointFromEvent(event)
    if (tool === 'sample') { sample(canvas, start); return }
    if (tool === 'select' || tool === 'text') return
    if (!layer.visible || layer.locked || layer.opacity === 0) { report('Select a visible, unlocked layer to paint.'); return }
    canvas.setPointerCapture(event.pointerId)
    drawing.current = { id: event.pointerId, mode: tool, start, mark: {
      id: crypto.randomUUID(), points: [start], width, color,
      brush: { layerId: layer.id, opacity, erase: tool === 'eraser' || event.button === 5, canvasWidth: canvas.clientWidth },
    } }
    redraw()
  }
  const pointerMove = (event: PointerEvent<HTMLCanvasElement>) => {
    if (pan.current?.id === event.pointerId) {
      const { x, y } = pan.current
      setView({ ...view, x: event.clientX - x, y: event.clientY - y })
      return
    }
    const current = drawing.current
    if (!current || current.id !== event.pointerId) return
    if (current.mode === 'pen' || current.mode === 'eraser') {
      const samples = event.nativeEvent.getCoalescedEvents?.()
      for (const raw of samples?.length ? samples : [event.nativeEvent]) {
        const p = pointFromEvent(raw)
        const last = current.mark.points.at(-1)!
        if (Math.hypot(p.x - last.x, p.y - last.y) > .00035) current.mark.points.push(p)
      }
    } else {
      const canvas = event.currentTarget
      current.mark.points = shapePoints(current.mode, current.start, pointFromEvent(event), canvas.width / canvas.height, event.shiftKey)
    }
    redraw()
  }
  const finish = (event: PointerEvent<HTMLCanvasElement>, cancel: boolean) => {
    if (event.pointerId === pan.current?.id) pan.current = undefined
    const current = drawing.current
    if (!current || current.id !== event.pointerId) return
    if (!cancel) pointerMove(event)
    drawing.current = undefined
    if (cancel) { redraw(); return }
    const mark = current.mark
    if (mark.points.length > 10000 || doc.strokes.length >= 1000 || doc.strokes.reduce((n, s) => n + s.points.length, mark.points.length) > 50000) {
      report('This stroke would exceed the sketch limit. Save the picture and continue on a new layer over that image.')
      redraw()
      return
    }
    commit({ ...doc, strokes: [...doc.strokes, mark] })
  }
  return { view, fit, zoomBy, pointFromEvent, hand: space || tool === 'hand',
    handlers: { onPointerDown: pointerDown, onPointerMove: pointerMove,
      onPointerUp: (e: PointerEvent<HTMLCanvasElement>) => finish(e, false),
      onPointerCancel: (e: PointerEvent<HTMLCanvasElement>) => finish(e, true),
      onLostPointerCapture: (e: PointerEvent<HTMLCanvasElement>) => finish(e, true) } }
}
