import { useEffect, useRef, useState } from 'react'
import { LoaderCircle, RefreshCw, Scissors } from 'lucide-react'
import { studioApi } from '../api'
import type { AssetSummary, ImageCutoutReadiness, JobSummary } from '../types'

/**
 * Cut out: this picture with its background removed, as a new revision.
 *
 * ComfyUI does the work with its own background removal nodes, so the panel
 * first asks whether ComfyUI has them and the model, and says what to install
 * and where when it does not. Nothing is sent until the artist presses the
 * button, and the picture it came from stays in the stack.
 *
 * The panel follows its own job, so the open stack shows the new revision
 * when ComfyUI finishes, or says plainly why there is none.
 *
 * A cut out made elsewhere needs none of this: Import revision takes a PNG
 * with transparency as it is.
 */
export default function CutOutPicture({ asset, onQueued, onFinished }: {
  asset: AssetSummary
  onQueued: (message: string) => void
  /** The cut out is in the stack: the id of its new revision. */
  onFinished: (revisionId: string) => void
}) {
  const [readiness, setReadiness] = useState<ImageCutoutReadiness>()
  const [readinessError, setReadinessError] = useState<string>()
  const [attempt, setAttempt] = useState(0)
  const [busy, setBusy] = useState(false)
  const [queued, setQueued] = useState(false)
  const [error, setError] = useState<string>()
  // The job outlives a change of revision in the stack; only leaving the
  // picture stops the panel asking after it.
  const following = useRef(true)
  useEffect(() => { following.current = true; return () => { following.current = false } }, [])

  useEffect(() => {
    let live = true
    setReadiness(undefined); setReadinessError(undefined); setQueued(false); setError(undefined)
    studioApi.cutoutReadiness(asset.id)
      .then(answer => { if (live) setReadiness(answer) })
      .catch(reason => { if (live) setReadinessError(reason instanceof Error ? reason.message : 'Could not ask whether this picture can be cut out.') })
    return () => { live = false }
  }, [asset.id, attempt])

  const cutOut = async () => {
    setBusy(true); setError(undefined)
    try {
      const job = await studioApi.cutOut(asset.id)
      setQueued(true)
      onQueued(`Cutting out ${asset.displayName || asset.originalFileName}. The new revision appears in this stack when ComfyUI finishes.`)
      void follow(job)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The cut out could not be queued.')
    } finally { setBusy(false) }
  }

  const follow = async (job: JobSummary) => {
    let latest = job
    while (following.current && (latest.state === 'Queued' || latest.state === 'Running')) {
      await new Promise(resolve => window.setTimeout(resolve, 1000))
      try { latest = await studioApi.job(job.id) } catch { /* the next look may answer */ }
    }
    if (!following.current) return
    if (latest.state === 'Completed' && latest.outputAssetId) onFinished(latest.outputAssetId)
    else if (latest.state !== 'Queued' && latest.state !== 'Running') {
      setQueued(false)
      setError(latest.error ? `The cut out did not finish: ${latest.error}` : 'The cut out did not finish.')
    }
  }

  return <section className="cutout-picture" data-testid="cutout-picture">
    <h3>Cut out</h3>
    {readinessError
      ? <div role="alert">
          <p className="form-error">{readinessError}</p>
          <button type="button" className="secondary compact" onClick={() => setAttempt(value => value + 1)}><RefreshCw size={14} />Check again</button>
        </div>
      : readiness === undefined
      ? <p className="model-note"><LoaderCircle className="spin" size={14} /> Asking ComfyUI whether it can cut this out…</p>
      : <>
          <p className="model-note" data-testid="cutout-readiness" data-state={readiness.state}>{readiness.detail}</p>
          {readiness.missingModels.length > 0 && <ul className="cutout-missing" aria-label="Files ComfyUI needs">
            {readiness.missingModels.map(model => <li key={`${model.folder}/${model.file}`}><code>{model.file}</code> in <code>ComfyUI/models/{model.folder}</code></li>)}
          </ul>}
          {readiness.missingNodes.length > 0 && <p className="model-note">ComfyUI lacks these nodes: {readiness.missingNodes.join(', ')}. They ship with current ComfyUI; update it, then check again.</p>}
          {queued
            ? <p className="model-note" role="status" data-testid="cutout-queued"><LoaderCircle className="spin" size={14} /> Cut out queued. It keeps going if you leave this screen.</p>
            : readiness.canCutOut
            ? <button type="button" className="primary compact" data-testid="cutout-action" disabled={busy} onClick={() => void cutOut()}>
                {busy ? <LoaderCircle className="spin" size={15} /> : <Scissors size={15} />}Cut out background
              </button>
            : readiness.state !== 'NotAPicture' && <button type="button" className="secondary compact" onClick={() => setAttempt(value => value + 1)}><RefreshCw size={14} />Check again</button>}
          {error && <p className="form-error" role="alert">{error}</p>}
          <p className="model-note cutout-import-note">Already have a cut out? <strong>Import revision</strong> takes a PNG with transparency as it is.</p>
        </>}
  </section>
}
