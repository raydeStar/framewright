import { useEffect, useRef, useState } from 'react'
import { Download, Pause, Play, Plus, Save, Trash2 } from 'lucide-react'
import { studioApi } from '../api'
import type { JobSummary, MusicCompositionDocument, MusicCompositionRevisionSummary, MusicCompositionSummary, MusicRenderSummary, MusicSection } from '../types'
import './localScore.css'

const instruments = ['piano', 'cello', 'guitar', 'bass', 'drums']
const styles = ['piano', 'duet', 'build', 'rock', 'chorus', 'finale']
const defaults = { seed: 1729, room: 0.41, feeling: 0.78, glue: true, gains: { piano: 0, cello: -5.5, guitar: -1.3, bass: -1, drums: -3.5 } as Record<string, number> }
type Options = typeof defaults
type Snapshot = { score?: { beats: number; tracks: Record<string, number[][]> }; engine?: string }
function parse<T>(text: string | undefined, fallback: T): T {
  try { return JSON.parse(text ?? '') ?? fallback } catch { return fallback }
}

const initial: MusicCompositionDocument = {
  title: 'Window light', key: 'D minor', description: 'A piano phrase answered by a low bow.',
  meter: '4/4', tempo: 108, style: 'Chamber rock', performancePrompt: 'Instrumental',
  sections: [{ id: 'a', type: 'duet', lyrics: '', bars: 4, chords: ['Dm', 'Bb', 'F', 'C'], melody: 'D5 A4 F5 E5 D5 C5 A4/2' }],
}
const report = (take: MusicRenderSummary) => parse<{ levels?: { outputLufs: number; outputTruePeakDb: number }; settings?: Options }>(take.settingsJson, {})
const clock = (n: number) => Math.floor(n / 60) + ':' + String(Math.floor(n % 60)).padStart(2, '0')

function Audition({ takes, parts, place, recall }: { takes: MusicRenderSummary[]; parts: string[]; place: (take: MusicRenderSummary) => void; recall: (options: Options) => void }) {
  const [a, setA] = useState(takes.length > 1 ? 1 : 0)
  const [b, setB] = useState(0)
  const [side, setSide] = useState(0)
  const [playing, setPlaying] = useState(false)
  const [position, setPosition] = useState(0)
  const [duration, setDuration] = useState(0)
  const [error, setError] = useState('')
  const players = useRef<(HTMLAudioElement | null)[]>([])
  const pair = takes.length > 1 ? [takes[a], takes[b]] : [takes[a]]
  const current = pair[side]
  const stats = report(current)
  const levels = pair.map(t => report(t).levels?.outputLufs ?? -18)
  const level = Math.min(...levels)
  const root = '/api/music/local/' + current.id + '/files/'
  const gain = (index: number) => Math.min(1, 10 ** ((level - levels[index]) / 20))
  const pause = () => { players.current.forEach(el => el?.pause()); setPlaying(false) }
  const seek = (s: number) => { players.current.forEach(el => { if (el) el.currentTime = s }); setPosition(s) }
  const listen = async () => {
    if (playing) { pause(); return }
    setError('')
    if (position >= duration - 0.06) seek(0)
    try {
      await Promise.all(players.current.map((el, i) => {
        if (!el) return
        el.volume = gain(i)
        el.muted = side !== i
        return el.play()
      }))
      setPlaying(true)
    } catch { pause(); setError('Playback could not start. Check the local audio files.') }
  }
  const change = (index: number) => {
    const now = players.current[side]?.currentTime ?? position
    const next = players.current[index]
    if (next && Math.abs(next.currentTime - now) > 0.025) next.currentTime = now
    players.current.forEach((el, i) => { if (el) { el.muted = i !== index; el.volume = gain(i) } })
    setSide(index)
  }
  return <section className="score-listen" aria-label="Compare local renders">
    <div className="score-row"><strong>{pair.length === 2 ? 'Compare takes' : 'Listen'}</strong><span>{level.toFixed(1)} LUFS · matched by gain</span></div>
    {pair.map((item, index) => <div key={index} className="score-row">
      <audio ref={node => { players.current[index] = node }} preload="metadata" src={item.assetUrl}
        onLoadedMetadata={e => setDuration(e.currentTarget.duration)}
        onTimeUpdate={e => { if (side === index) setPosition(e.currentTarget.currentTime) }} onEnded={pause} />
      <button type="button" className="secondary" aria-pressed={side === index} onClick={() => change(index)}>Hear {index ? 'B' : 'A'}</button>
      <select value={index ? b : a} aria-label={'Recording ' + (index ? 'B' : 'A')} onChange={e => {
        pause(); seek(0); (index ? setB : setA)(Number(e.target.value))
      }}>{takes.map((t, i) => <option key={t.id} value={i}>Take {takes.length-i} · {Math.round((report(t).settings?.room ?? 0)*100)}% room · {new Date(t.createdAt).toLocaleTimeString()}</option>)}</select>
    </div>)}
    <div className="score-row">
      <button className="primary" onClick={() => void listen()}>{playing ? <Pause size={15} /> : <Play size={15} />}{playing ? 'Pause' : 'Play'}</button>
      <input aria-label="Listening position" type="range" min={0} max={duration || 1} step={0.01} value={position} onChange={e => seek(Number(e.target.value))} />
      <span>{clock(position)} / {clock(duration)}</span>
    </div>
    {error && <p role="alert">{error}</p>}
    <div className="score-files"><a href={current.assetUrl} download><Download size={14}/> FLAC</a>
      {['score.mid','score.json','receipt.json',...parts.map(p => p+'.wav')].map(file => <a key={file} href={root+file} download>{file}</a>)}
    </div>
    <div className="score-row">
      <button className="secondary compact" onClick={() => place(current)}>Add to Music lane</button>
      {stats.settings && <button className="secondary compact" onClick={() => recall(stats.settings!)}>Recall this mix</button>}
      <span>{stats.levels?.outputTruePeakDb.toFixed(1)} dBTP</span>
    </div>
  </section>
}

interface Props {
  selected?: MusicCompositionSummary
  revision?: MusicCompositionRevisionSummary
  onSelect: (id: string) => void
  onSave: (doc: MusicCompositionSummary) => void
  onPlace: (item: MusicRenderSummary) => void
  onStart: (job: JobSummary) => void
  pending?: string
}

export default function LocalScore({ selected, revision, onSelect, onSave, onStart, onPlace, pending }: Props) {
  const snapshot = parse<Snapshot>(revision?.planArtifactManifestJson, {})
  const local = snapshot.engine === 'score-1' && snapshot.score
  const base = revision?.composition ?? initial
  const [doc, setDoc] = useState<MusicCompositionDocument>(base)
  const [opts, setOpts] = useState<Options>(defaults)
  const [status, setStatus] = useState<{ready: boolean; detail: string}>()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [imported, setImported] = useState<unknown>()
  const dirty = JSON.stringify(doc) !== JSON.stringify(base) || !!imported
  const current = !selected || revision?.id === selected.currentRevisionId
  const parts = local ? instruments.filter(name => local.tracks[name]) : []
  const takes = (revision?.renders ?? []).filter(t => t.renderer === 'Local score')
  const blocked = busy || !!pending || !status?.ready
  const check = () => { void studioApi.localMusicStatus().then(setStatus).catch(() => setStatus({ ready:false, detail:'Local instruments could not be reached.' })) }
  useEffect(() => { check() }, [])
  const patch = (i: number, row: Partial<MusicSection>) => setDoc({ ...doc, sections:doc.sections.map((item, k) => k===i ? { ...item, ...row } : item) })
  const submit = async (kind: 'save'|'render') => {
    if (blocked) return
    setBusy(true); setError('')
    try {
      if (kind === 'save') {
        const composition = { ...doc, sections:doc.sections.map(s => ({ ...s, chords:s.chords.filter(Boolean) })) }
        onSave(await studioApi.planLocalMusic({ composition, score:imported, compositionId:selected?.id, expectedRevisionId:revision?.id }))
      } else if (revision && local && !dirty) onStart(await studioApi.renderLocalMusic(revision.id, opts))
    } catch (e) { setError(e instanceof Error ? e.message : 'The score could not be processed.') }
    finally { setBusy(false) }
  }
  return <div className="local-score">
    <div className="score-row"><h3>Local instruments</h3>
      {selected && revision && <select aria-label="Local score revision" value={revision.id} onChange={e => onSelect(e.target.value)}>
        {selected.revisions.map(r => <option key={r.id} value={r.id}>v{r.revisionNumber} · {r.editSummary}</option>)}
      </select>}
    </div>
    <small>{status?.detail ?? 'Checking the local engine…'} {status && !status.ready && <button className="secondary compact" onClick={check}>Retry</button>}</small>
    {takes.length > 0 && <Audition key={takes[0].id} takes={takes} parts={parts} place={onPlace} recall={setOpts}/>}
    {local && <div className="score-parts">{parts.map(p => <span key={p}>{p} <b>{local.tracks[p].length}</b></span>)}<small>{clock(local.beats*60/base.tempo)} · v{revision?.revisionNumber}</small></div>}
    {local && <section className="score-block">
      <div className="score-row"><strong>Performance & mix</strong><button className="secondary compact" onClick={() => setOpts({ ...opts, feeling:0, room:0, glue:false })}>Dry</button>
        <button className="secondary compact" onClick={() => setOpts({ ...opts, feeling:0.78, room:0.41, glue:true })}>Live room</button></div>
      <div className="score-sliders">
        {(['feeling','room'] as const).map(key => <label key={key}>{key==='room'?'Room':'Timing variation'} · {Math.round(opts[key]*100)}%
          <input type="range" min="0" max="1" step=".01" value={opts[key]} onChange={e => setOpts({...opts,[key]:Number(e.target.value)})}/></label>)}
        {parts.map(p => <label key={p}>{p} · {opts.gains[p] ?? 0} dB<input type="range" min="-36" max="12" step=".5" value={opts.gains[p] ?? 0} onChange={e => setOpts({...opts,gains:{...opts.gains,[p]:Number(e.target.value)}})}/></label>)}
      </div>
      <div className="score-row"><label>Seed<input type="number" value={opts.seed} min="0" max="2147483647" onChange={e => setOpts({...opts,seed:Number(e.target.value)})}/></label>
        <label className="score-glue"><input type="checkbox" checked={opts.glue} onChange={e => setOpts({...opts,glue:e.target.checked})}/> Mix compression</label>
        <button className="primary" disabled={blocked || dirty} onClick={() => void submit('render')}><Play size={16}/>{pending ?? 'Render locally'}</button></div>
    </section>}
    <details open={!local} className="score-block"><summary>{local ? 'Edit the lead sheet' : 'Write an instrumental'}</summary>
      <div className="score-row"><label>Composition title<input value={doc.title} onChange={e => setDoc({...doc,title:e.target.value})}/></label>
      <label>Tempo<input type="number" min={30} max={300} value={doc.tempo} onChange={e => setDoc({...doc,tempo:Number(e.target.value)})}/></label>
      <label>Key<input value={doc.key} onChange={e => setDoc({...doc,key:e.target.value})}/></label>
      <label>Meter<input value={doc.meter} onChange={e => setDoc({...doc,meter:e.target.value})}/></label></div>
      <p>One chord per bar. Write pitches in quarter notes, such as D5 A4/0.5 R/0.5 F5/2. Leave the melody blank for a chord-based phrase. Patterns repeat to the section length.</p>
      {doc.sections.map((s,i) => <article key={s.id} className="score-section">
        <div className="score-row"><strong>{i+1}</strong><label>Arrangement<select value={s.type} onChange={e => patch(i,{type:e.target.value})}>
          {[...new Set([...styles,s.type])].map(v => <option key={v}>{v}</option>)}</select></label>
          <label>Bars<input type="number" min="1" max="128" value={s.bars} onChange={e => patch(i,{bars:Number(e.target.value)})}/></label>
          <label>Chords<input value={s.chords.join(' ')} onChange={e => patch(i,{chords:e.target.value.split(/[ ,]+/)})}/></label>
          <button aria-label={'Remove section '+(i+1)} className="secondary compact" disabled={doc.sections.length===1} onClick={() => setDoc({...doc,sections:doc.sections.filter((_,k) => k!==i)})}><Trash2 size={15}/></button>
        </div>
        <label>Melody<input value={s.melody} onChange={e => patch(i,{melody:e.target.value})}/></label>
      </article>)}
      <button className="secondary compact" disabled={doc.sections.length>=32} onClick={() => setDoc({...doc,sections:[...doc.sections,{...doc.sections[doc.sections.length-1],id:crypto.randomUUID(),type:'rock'}]})}><Plus size={15}/>Add section</button>
      <label>Optional performance file · score.json<input type="file" accept=".json" onChange={async e => {
        const file = e.currentTarget.files?.[0]
        setImported(undefined)
        if (!file) return
        try { if (file.size>1800000) throw Error(); const v = JSON.parse(await file.text()); if (v.version!==1 || !v.tracks) throw Error(); setImported(v); setError('') }
        catch { setError('Select a valid Framewright performance file under 1.8 MB.') }
      }}/></label>
      <p>{!current ? 'Select the latest revision to edit.' : imported ? 'Imported notes replace automatic parts. Match the tempo and total bars.' : 'Saving writes a new score with freshly arranged parts. Earlier performances stay available.'}</p>
      <button className="secondary" disabled={blocked || !current || !!local && !dirty} onClick={() => void submit('save')}><Save size={15}/>{local ? 'Save new arrangement' : 'Save local score'}</button>
    </details>
    {error && <p className="form-error" role="alert">{error}</p>}
  </div>
}
