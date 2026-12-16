import type { AssetGenerationDraft, AssetSummary } from './types'

export type PadInfo = {
  assetName: string
  prompt: string
  underlayAssetId?: string
  showUnderlay: boolean
  aspect?: number
  pixels?: number
  modified: number
}

const prefix = 'storyboard-sketch:'
export const storageKey = (subjectId: string) => prefix + subjectId
const padKey = (project: string) => 'pad-' + project + '-'
const recent = (project: string) => 'last-drawing:' + project

export function readPad(id: string): PadInfo | undefined {
  try {
    const info = JSON.parse(localStorage.getItem(storageKey(id)) ?? '{}').padInfo as PadInfo | undefined
    if (!info || typeof info.assetName !== 'string' || typeof info.prompt !== 'string') return
    if (info.underlayAssetId && !/^[a-f0-9-]{36}$/i.test(info.underlayAssetId)) return
    return info
  } catch { return }
}

/** Keep each project's loose drawings separate from the drafts attached to shots. */
export function localDrawings(project: string) {
  const files: { id: string; info: PadInfo }[] = []
  try {
    for (let n = 0; n < localStorage.length; n++) {
      const key = localStorage.key(n)
      if (!key?.startsWith(storageKey(padKey(project)))) continue
      const id = key.slice(prefix.length)
      const info = readPad(id)
      if (info) files.push({ id, info })
    }
  } catch { return [] }
  return files.sort((a, b) => (b.info.modified || 0) - (a.info.modified || 0))
}

export function drawingDraft(project: string, options: { from?: AssetSummary; id?: string; name?: string; aspect?: number } = {}): AssetGenerationDraft {
  const { from, id, name, aspect } = options
  const start = padKey(project)
  let chosen = start + 'blank'
  if (from) chosen = start + from.id
  else if (aspect) chosen = start + 'sheet-' + crypto.randomUUID()
  else if (id?.startsWith(start)) chosen = id
  else {
    try {
      const last = localStorage.getItem(recent(project))
      if (last?.startsWith(start + 'sheet-') && readPad(last)) chosen = last
    } catch { /* The pad reports whether storage is available after hydration. */ }
  }
  return { id: chosen, padProjectId: project, paperAspect: aspect, name: name || (from ? from.displayName + ' study' : 'Untitled drawing'),
    initialPrompt: '', route: 'fast', underlayAssetId: from?.id, references: [] }
}

export function rememberDrawing(project: string, id: string) {
  // Opening a study from an image should not displace the last freehand canvas.
  const start = padKey(project)
  if (id === start + 'blank' || id.startsWith(start + 'sheet-')) localStorage.setItem(recent(project), id)
}
