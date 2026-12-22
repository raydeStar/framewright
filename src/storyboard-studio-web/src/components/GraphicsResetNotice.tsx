import { graphicsResetMessage, type GraphicsState } from '../graphicsReset'

/**
 * Says over a 3D view that its picture went with the graphics device, and
 * offers the way back when the browser does not return it. The region is
 * always there and empty while the view draws, so a screen reader hears the
 * change rather than a region that appeared already speaking.
 */
export default function GraphicsResetNotice({ state, onReopen }: { state: GraphicsState; onReopen: () => void }) {
  return <div className="graphics-reset" data-testid="graphics-reset" role="status">
    {state !== 'live' && <div className="graphics-reset-card">
      <p>{graphicsResetMessage[state]}</p>
      {state !== 'lost' && <button type="button" onClick={onReopen}>Reopen view</button>}
    </div>}
  </div>
}
