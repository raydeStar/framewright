/**
 * What a 3D view knows about its drawing context.
 *
 * The browser can take a WebGL context away at any moment: a graphics driver
 * update, a driver reset after a frame took too long, or WebKit evicting its
 * oldest context when a page holds too many. Everything the GPU held goes with
 * it -- every uploaded geometry, texture and render target -- while the scene,
 * its camera and the files it was loaded from are all still in the page. The
 * browser gives a context back only to a page that asks for it.
 *
 * - `live`: drawing normally.
 * - `lost`: the context is gone and the browser has been asked for it back.
 * - `stalled`: it has not come back after a short wait, so the view offers to reopen.
 * - `refused`: reopening was tried and the browser would not give a new context yet.
 */
export type GraphicsState = 'live' | 'lost' | 'stalled' | 'refused'

/**
 * How long a lost context is waited for before the view offers to reopen.
 * A restarted GPU process or a reset driver is normally back within a second
 * or two; a context the browser evicted or gave up on never is.
 */
export const graphicsRestoreWait = 3000

export const graphicsResetMessage: Record<Exclude<GraphicsState, 'live'>, string> = {
  lost: 'The graphics device was reset. Restoring the view…',
  stalled: 'The graphics device was reset and the view did not come back. Reopen it to draw it again; nothing in it is lost.',
  refused: 'The graphics device is not ready yet. Wait a moment, then reopen the view again.',
}

export interface GraphicsResetHandlers {
  /** The context is gone. Nothing drawn now reaches the screen. */
  lost: () => void
  /** It did not come back in time. */
  stalled: () => void
  /** It came back empty, and everything the view drew into it must be drawn again. */
  restored: () => void
}

/**
 * Listens for one canvas losing its context and getting it back, and returns
 * the function that stops listening. A view stops listening before it releases
 * its own context on purpose, so closing a view is never reported as a reset.
 */
export function watchGraphicsReset(canvas: EventTarget, handlers: GraphicsResetHandlers, wait = graphicsRestoreWait) {
  let timer: ReturnType<typeof setTimeout> | undefined
  const lost = (event: Event) => {
    // A context whose loss is not prevented is never given back.
    event.preventDefault()
    clearTimeout(timer)
    timer = setTimeout(() => { timer = undefined; handlers.stalled() }, wait)
    handlers.lost()
  }
  const restored = () => {
    clearTimeout(timer)
    timer = undefined
    handlers.restored()
  }
  canvas.addEventListener('webglcontextlost', lost)
  canvas.addEventListener('webglcontextrestored', restored)
  return () => {
    clearTimeout(timer)
    timer = undefined
    canvas.removeEventListener('webglcontextlost', lost)
    canvas.removeEventListener('webglcontextrestored', restored)
  }
}
