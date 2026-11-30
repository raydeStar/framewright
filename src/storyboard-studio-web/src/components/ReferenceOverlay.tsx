import { ExternalLink, X } from 'lucide-react'
import Dialog from './Dialog'
import RevisionTime from './RevisionTime'
import type { AssetSummary } from '../types'

/**
 * A model's reference image, laid over the model rather than in place of it.
 * Closing it (the X, Escape, or a click outside the picture) leaves the model
 * page exactly as it was: the same revision, the same camera, nothing reloaded,
 * because nothing underneath was ever taken down. The image's own page is one
 * button away for anything more than looking.
 */
export default function ReferenceOverlay({ image, modelName, onClose, onOpenPage }: {
  image: AssetSummary
  /** The model it is the reference for, named in the heading. */
  modelName: string
  onClose: () => void
  /** Opens the image's own page; left out where there is none to go to. */
  onOpenPage?: () => void
}) {
  return <Dialog className="reference-overlay" onClose={onClose} labelledBy="reference-overlay-title" initialFocus="[data-testid=reference-overlay-close]">
    <div className="reference-overlay-panel" data-testid="reference-overlay">
      <header>
        <div>
          <p className="eyebrow">Reference image · {modelName}</p>
          <h2 id="reference-overlay-title">{image.displayName}</h2>
        </div>
        {onOpenPage && <button type="button" className="secondary compact" data-testid="reference-overlay-page" onClick={onOpenPage}>
          <ExternalLink size={14} />Open image page
        </button>}
        <button type="button" className="reference-overlay-close" data-testid="reference-overlay-close" aria-label="Close the reference image and return to the model" title="Close (Esc)" onClick={onClose}>
          <X size={20} />
        </button>
      </header>
      <figure>
        <img src={image.contentUrl} alt={image.displayName} />
        <figcaption>
          {image.width && image.height ? `${image.width} × ${image.height}` : image.originalFileName}
          {image.revisionNumber ? ` · v${image.revisionNumber}` : ''}
          <RevisionTime at={image.createdAt} prefix=" · " />
        </figcaption>
      </figure>
    </div>
  </Dialog>
}
