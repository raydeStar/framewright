import { useEffect, useState } from 'react'
import { studioApi } from '../api'
import { describeBlockingObject, describePlacement, describeSceneStill } from '../sceneBlocking'
import type { ReferenceSummary, SceneBlockingContractSummary, SceneShotBindingSummary } from '../types'

/**
 * What a render from one of this shot's scene stills tells the generator
 * about the still's objects. The service works it out from the still's frozen
 * scene and camera, so the panel only reads: changing it means changing the
 * scene and rendering a new still. It shows nothing for a shot with no scene
 * still.
 */
export default function BlockoutContract({ shotId, shotVersion, references }: { shotId: string; shotVersion: number; references: readonly ReferenceSummary[] }) {
  const [stills, setStills] = useState<SceneShotBindingSummary[]>([])
  // The newest still, unless the artist chose another of this shot's stills.
  const [picked, setPicked] = useState<string>()
  const selectedId = picked && stills.some(still => still.id === picked) ? picked : stills[0]?.id
  const [contract, setContract] = useState<SceneBlockingContractSummary>()
  const [error, setError] = useState<string>()

  useEffect(() => {
    let current = true
    studioApi.shotSceneStills(shotId)
      .then(rows => { if (!current) return; setStills(rows); setError(undefined) })
      .catch(reason => { if (current) setError(reason instanceof Error ? reason.message : 'The scene stills could not be loaded.') })
    return () => { current = false }
  }, [shotId, shotVersion])

  useEffect(() => {
    if (!selectedId) { setContract(undefined); return }
    let current = true
    setError(undefined)
    studioApi.sceneStillBlocking(selectedId)
      .then(result => { if (current) setContract(result) })
      .catch(reason => { if (current) { setContract(undefined); setError(reason instanceof Error ? reason.message : 'The blocking contract could not be worked out.') } })
    return () => { current = false }
  }, [selectedId])

  if (stills.length === 0 && !error) return null
  const shown = contract?.bindingId === selectedId ? contract : undefined
  return <section className="inspector-section blockout-contract" data-testid="blockout-contract" aria-labelledby="blockout-contract-heading">
    <h3 id="blockout-contract-heading">What the generator will be told</h3>
    {stills.length > 1
      ? <label>Scene still<select aria-label="Scene still for the blocking contract" value={selectedId} onChange={event => setPicked(event.target.value)}>
        {stills.map(still => <option key={still.id} value={still.id}>{describeSceneStill(still)}</option>)}
      </select></label>
      : stills[0] && <p className="blockout-source">From {describeSceneStill(stills[0])}</p>}
    {error && <p className="form-error" role="alert">{error}</p>}
    {shown && <>
      {shown.objects.length === 0
        ? <p className="inspector-empty">No object of the scene is in this still's frame, so there is nothing to place.</p>
        : <ol className="blockout-objects">
          {shown.objects.map(item => <li key={item.instanceId}>
            <strong>{item.name}</strong>
            <span>{describeBlockingObject(item, references)}</span>
            <small>{describePlacement(item)}</small>
          </li>)}
        </ol>}
      {shown.omitted.length > 0 && <p className="blockout-left-out">Left out: {shown.omitted.map(item => `${item.name} (${item.reason})`).join(', ')}</p>}
      {shown.grounds.length > 0 && <p className="blockout-left-out">Ground: {shown.grounds.join(', ')}</p>}
      {shown.contract && <details className="blockout-text">
        <summary>Exact words</summary>
        <pre aria-label="Blocking contract text">{shown.contract}</pre>
      </details>}
      <p className="inspector-footnote">Worked out from the still's saved scene and camera, so it is read-only. To change it, change the scene and render a new still.</p>
    </>}
  </section>
}
