import { useEffect, useMemo, useRef, useState, type ReactNode, type RefObject } from 'react'
import { ArrowLeft, ChevronLeft, ChevronRight, Download, ImagePlus, ListMusic, Music2, Pause, Play, Repeat1, Star, X } from 'lucide-react'
import type { AssetSummary, MusicCompositionRevisionSummary } from '../types'
import { studioApi } from '../api'
import { clock, musicGuide, nowPlaying, readBook, scoreFor, stamp, trackTitle, type Passage } from '../musicGuide'
import Dialog from './Dialog'
import { DirectorModeButton } from './AssetDirectorMode'
import './musicPlayer.css'

type Library = { asset: AssetSummary; assets: AssetSummary[] }
export type Listening = {
  assets: AssetSummary[]
  autoStart: boolean
  onSwitch: (id: string, play: boolean) => void
  onCover: (image: AssetSummary) => void
}

function useScore(asset: AssetSummary) {
  const [revision, setRevision] = useState<MusicCompositionRevisionSummary>()
  const [error, setError] = useState(false)
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    let cancelled = false
    async function read() {
      setError(false)
      const list = await studioApi.musicCompositions()
      if (cancelled) return
      let match = scoreFor(list, asset.id)
      // The index only contains current scores. Older performances must
      // never inherit the words from the newest revision of a song.
      for (const song of list) {
        if (cancelled || match) break
        if (song.currentRevisionNumber > 1 && !song.revisions.some(r => r.renders.some(t => t.assetId === asset.id))) {
          const full = await studioApi.musicComposition(song.id)
          match = scoreFor([full], asset.id)
        }
      }
      if (!cancelled) setRevision(match)
    }
    void read().catch(() => { if (!cancelled) setError(true) })
    return () => { cancelled = true }
  }, [asset.id, attempt])
  return { revision, error, retry: () => setAttempt(n => n + 1) }
}

function ChooseCover({ asset, assets, done, close }: Library & { done: Listening['onCover']; close: () => void }) {
  const [query, setQuery] = useState('')
  const [selected, setSelected] = useState(asset.referenceAssetId ?? '')
  const [message, setMessage] = useState('')
  const [saving, setSaving] = useState(false)
  const images = assets.filter(a => a.projectId === asset.projectId && a.kind === 'Image' && !a.isArchived &&
    (!a.revisionFamilyId || a.isCurrentRevision) && a.displayName.toLowerCase().includes(query.trim().toLowerCase()))
  async function save() {
    setSaving(true)
    try {
      const current = await studioApi.assets(true)
      const record = current.find(a => a.projectId === asset.projectId && a.id === asset.id)
      if (!record || record.referenceAssetId !== asset.referenceAssetId) throw new Error('The cover changed. Close this picker and reopen the recording.')
      if (selected && !current.some(a => a.id === selected && a.kind === 'Image' && a.projectId === asset.projectId && !a.isArchived)) throw new Error('That image is no longer available.')
      done(await studioApi.setAssetReference(asset.id, selected || null))
      close()
    } catch (reason) { setMessage(reason instanceof Error ? reason.message : 'Could not save this cover.') }
    finally { setSaving(false) }
  }
  return <Dialog className="record-picker" onClose={() => { if (!saving) close() }} labelledBy="record-picker-title">
    <div><h2 id="record-picker-title">Cover art</h2><button aria-label="Close cover picker" className="secondary" onClick={close} disabled={saving}><X size={18}/></button></div>
    <p>Choose a library image for this recording. Import new images from the asset library.</p>
    <input type="search" aria-label="Find cover art" placeholder="Search images" value={query} onChange={e => setQuery(e.target.value)} />
    <section>{images.map(a => <button key={a.id} aria-pressed={a.id === selected} onClick={() => setSelected(a.id)}>
      <img loading="lazy" src={a.contentUrl} alt="" />{a.displayName}</button>)}
    {!images.length && <p>No matching images.</p>}</section>
    {message && <p role="alert">{message}</p>}
    <div><button className="secondary" onClick={() => setSelected('')} disabled={!selected || saving}>Clear selection</button>
      <button className="primary" disabled={saving || selected === (asset.referenceAssetId ?? '')} onClick={() => void save()}>{selected ? 'Set cover' : 'Remove cover'}</button></div>
  </Dialog>
}

// The media element plays the actual asset. Peak decoding is optional and
// limited to the open track. Unsupported or long recordings retain seeking.
function Peaks({ asset }: { asset: AssetSummary }) {
  const [path, setPath] = useState('')
  useEffect(() => {
    const stop = new AbortController()
    async function decode() {
      if (!asset.durationSeconds || asset.durationSeconds > 360 || asset.bytes > 48 * 1024 * 1024 || typeof OfflineAudioContext === 'undefined') return
      const response = await fetch(asset.contentUrl, { signal: stop.signal })
      if (!response.ok) return
      const bytes = await response.arrayBuffer()
      if (stop.signal.aborted) return
      const buffer = await new OfflineAudioContext(1, 1, 12000).decodeAudioData(bytes)
      if (stop.signal.aborted) return
      const samples = buffer.getChannelData(0)
      const data = Array.from({ length: 200 }, (_, i) => {
        let sum = 0
        const a = Math.floor(i * samples.length / 200), b = Math.floor((i + 1) * samples.length / 200)
        for (let n = a; n < b; n++) sum += samples[n] ** 2
        return Math.sqrt(sum / Math.max(1, b - a))
      })
      const peak = Math.max(.001, ...data)
      setPath(data.map((level, i) => {
        const h = 1 + 29 * Math.pow(level / peak, .62)
        return 'M' + (3 * i + 1.5) + ' ' + (31 - h).toFixed(1) + 'v' + (2 * h).toFixed(1)
      }).join(''))
    }
    void decode().catch(() => { /* The native audio player still works. */ })
    return () => stop.abort()
  }, [asset.bytes, asset.contentUrl, asset.durationSeconds])
  return <svg aria-hidden="true" className="record-wave" viewBox="0 0 600 62" preserveAspectRatio="none"><path d={path || 'M0 31h600'} strokeWidth={path ? 2 : 3} /></svg>
}

function ScoreLine({ current, jump }: { current: NonNullable<ReturnType<typeof nowPlaying>>; jump: (at: number) => void }) {
  const { section, index, pitch, bar, beat } = current
  const start = Math.floor(index / 4) * 4
  const bars = section.bars.slice(start, start + 4)
  const values = bars.flatMap(b => b.notes.map(n => n.midi))
  const min = Math.min(...values)
  const span = Math.max(8, Math.max(...values) - min)
  return <div className="record-score">
    <div className="record-meta"><b>{section.text} · Bar {section.first + index + 1}</b>
      <span>{bar.chord} {pitch && ' / ' + pitch.name}</span></div>
    <div className="record-roll">{bars.map((b, offset) => {
      const j = start + offset
      const at = section.at + (section.end - section.at) * j / section.bars.length
      return <button key={j} type="button" aria-current={j === index} onClick={() => jump(at)}
        aria-label={'Bar ' + (section.first + j + 1) + ' ' + b.chord + ' ' + b.notes.map(n => n.name).join(' ')}>
        <span>{b.chord || section.first + j + 1}</span>
        <svg viewBox="0 0 100 50" preserveAspectRatio="none" aria-hidden="true">
          {b.notes.map(n => <rect key={n.start} x={n.start * 100} width={Math.max(1, n.length * 100 - 1)}
            y={42 - (n.midi - min) / span * 38} height="4.5" rx="1" className={n === pitch ? 'sounding' : ''}><title>{n.name}</title></rect>)}
          {j === index && <path d={'M' + (beat * 100) + ' 0v50'} />}
        </svg></button>
    })}</div>
    <small>Written score · approximate timing</small>
  </div>
}

function FollowList({ index, follow, items, onBrowse }: { index: number; follow: boolean; items: ReactNode; onBrowse: () => void }) {
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const target = box.current?.querySelector<HTMLElement>('[aria-current=true]')
    const list = box.current
    if (follow && target && list) {
      list.scrollTop += target.getBoundingClientRect().top - list.getBoundingClientRect().top - (list.clientHeight - target.clientHeight) / 2
    } else if (list && follow && index < 0) list.scrollTop = 0
  }, [index, follow])
  return <div ref={box} className="record-lines" onWheel={onBrowse} onTouchMove={onBrowse}
    onKeyDown={e => { if (['PageDown','PageUp','ArrowDown','ArrowUp','Tab'].includes(e.key)) onBrowse() }}>{items}</div>
}

function Chapter({ part, active, jump }: { part: Passage; active: boolean; jump: (at: number) => void }) {
  const skipped = part.at >= part.end
  return <button type="button" className="record-section" disabled={skipped} aria-current={active} onClick={() => jump(part.at)}>
    <small>{skipped ? 'Score only' : clock(part.at)} · {part.text} · {part.bars.length} {part.bars.length === 1 ? 'bar' : 'bars'}</small>
    <span>{part.note || part.bars.map(b => b.chord).filter(Boolean).join('  ')}</span>
    {skipped && <span>{part.lyrics.join(' · ')}</span>}
  </button>
}

export function CueTools({ time, notes, change, onDraftChange }: {
  time: () => number; notes: string; change: (notes: string) => void; onDraftChange: (dirty: boolean) => void
}) {
  const [value, setValue] = useState('')
  const hasDraft = !!value.trim()
  useEffect(() => { onDraftChange(hasDraft) }, [hasDraft, onDraftChange])
  const [mode, setMode] = useState('★ ')
  const line = mode + value.trim()
  const tooLong = notes.length + line.length + 11 > 2000
  return <details className="record-tools"><summary>Add a listening cue</summary>
    <p>Stamp the current time, then save details. You can also paste LRC lyrics into Notes. Number chapters from 1 in score order.</p>
    <select aria-label="Cue type" value={mode} onChange={e => setMode(e.target.value)}>
      <option value="★ ">Highlight</option><option value="">Lyric line</option><option value="#">Chapter number and name</option>
    </select>
    <input aria-label="Cue text" value={value} onChange={e => setValue(e.target.value)} placeholder={mode === '#' ? '1 Intro' : 'Text for this moment'} />
    <button type="button" className="secondary" disabled={tooLong || !value.trim() || (mode === '#' && !/^[1-9]\d*\s+\S/.test(value.trim()))}
      onClick={() => { change((notes ? notes + '\n' : '') + stamp(time()) + line); setValue('') }}>Insert at playhead</button>
    {tooLong && <p role="alert">This cue would exceed the notes limit.</p>}
  </details>
}

export default function MusicPlayer({ asset, assets, autoStart, onSwitch, onCover, media, onDuration, onClose, directorMode, onDirectorMode, details, dirty }: Listening & {
  asset: AssetSummary; media: RefObject<HTMLMediaElement | null>; onDuration: (n: number) => void
  onClose: () => void; directorMode: boolean; onDirectorMode: (b: boolean) => void; details: ReactNode; dirty: boolean
}) {
  const [elapsed, setElapsed] = useState(0)
  const [duration, setDuration] = useState(asset.durationSeconds ?? 0)
  const [playing, setPlaying] = useState(false)
  const [loop, setLoop] = useState(false)
  const [active, setActive] = useState<'Lyrics' | 'Score notes' | 'Tracks'>()
  const [follow, setFollow] = useState(true)
  const [edit, setEdit] = useState(false)
  const [picker, setPicker] = useState(false)
  const [message, setMessage] = useState('')
  const { revision, error, retry } = useScore(asset)
  const scoreHref = useMemo(() => revision?.abcNotation ? 'data:text/plain;charset=utf-8,' + encodeURIComponent(revision.abcNotation) : undefined, [revision])
  const book = useMemo(() => readBook(asset.notes, duration), [asset.notes, duration])
  const { passages, lines, estimated } = useMemo(() => musicGuide(revision, book, duration), [revision, book, duration])
  const { cover, tracks } = useMemo(() => {
    const scoped = assets.filter(a => a.projectId === asset.projectId)
    const cover = scoped.find(a => a.id === asset.referenceAssetId && a.kind === 'Image')
    const tracks = scoped.filter(a => a.kind === 'Audio' && (a.id === asset.id || (!a.isArchived && (cover
      ? a.referenceAssetId === cover.id : a.collectionId === asset.collectionId))))
      .sort((a, b) => a.displayName.localeCompare(b.displayName, undefined, { numeric: true }))
    return { cover, tracks }
  }, [assets, asset])
  const part = nowPlaying(passages, elapsed)
  const lyric = lines.findLastIndex(l => elapsed >= l.at)
  const position = tracks.findIndex(a => a.id === asset.id)
  const available = active === 'Lyrics' ? lines.length : active === 'Score notes' ? passages.length : active === 'Tracks'
  const tab = available ? active : lines.length ? 'Lyrics' : passages.length ? 'Score notes' : 'Tracks'
  const title = trackTitle(asset.notes) || revision?.composition.title || asset.displayName
  const tune = revision?.composition
  const progress = duration ? Math.min(100, elapsed / duration * 100) : 0
  const skip = (offset: number) => tracks[(position + offset + tracks.length) % tracks.length]
  function navigate(id: string, play: boolean) {
    if (dirty && !window.confirm('Discard unsaved details and change songs?')) return
    media.current?.pause()
    onSwitch(id, play)
  }
  function play() {
    setMessage('')
    void media.current?.play().catch(() => setMessage('Playback stopped. Press Play to try again or download the audio.'))
  }
  function jump(at: number) {
    if (!media.current || !duration) return
    media.current.currentTime = Math.min(at, duration)
    setElapsed(media.current.currentTime)
  }
  useEffect(() => {
    if (!playing) return
    const tick = window.setInterval(() => { if (media.current) setElapsed(media.current.currentTime) }, 60)
    return () => window.clearInterval(tick)
  }, [media, playing])
  const album = cover?.displayName.replace(/\s+[-–·]\s+cover$/i, '') ?? asset.source
  return <div className={'record-view' + (directorMode ? ' immersive' : '')}>
    <header>
      <button type="button" className="secondary" onClick={() => { if (!dirty || window.confirm('Discard unsaved details and return to the library?')) onClose() }}><ArrowLeft size={16} />Asset library</button>
      <span>{album}</span>
      {cover && !directorMode && <button type="button" className="secondary record-cover-action" onClick={() => setPicker(true)} aria-label="Change cover" title="Change cover"><ImagePlus size={17}/></button>}
      {!directorMode && <button type="button" className="secondary" aria-expanded={edit} onClick={() => setEdit(!edit)}>Review &amp; details{dirty ? ' •' : ''}</button>}
      <DirectorModeButton active={directorMode} onClick={() => onDirectorMode(!directorMode)} />
    </header>
    <div className="record-body">
      <div className="record-content">
        <section className="record-deck" aria-label="Music player">
          <div className="record-sleeve">{cover ? <img src={cover.contentUrl} alt={album + ' cover'} /> : <Music2 size={60} />}
            {!directorMode && !cover && <button type="button" onClick={() => setPicker(true)}><ImagePlus size={15} />Add cover</button>}
          </div>
          <div className="record-info">
            <p className="record-meta">{tune ? [tune.key, tune.meter, tune.tempo + ' BPM'].filter(Boolean).join('   ·   ') : asset.source}</p>
            <h1>{title}</h1>
            <p className="record-desc">{book.description || tune?.description}</p>
            {book.moments.map((m, i) => <button type="button" className="record-star" key={i} onClick={() => { jump(m.at); play() }}>
              <Star size={14} />{clock(m.at)} · {m.text}</button>)}
          </div>
          <div className="record-transport">
            <audio data-testid="asset-player" ref={node => { media.current = node }} preload="metadata" autoPlay={autoStart} loop={loop} src={asset.contentUrl}
              onLoadedMetadata={e => { const d = e.currentTarget.duration; if (d > 0 && Number.isFinite(d)) { setDuration(d); onDuration(d) } }}
              onPlay={() => { setMessage(''); setPlaying(true) }} onPause={() => setPlaying(false)}
              onTimeUpdate={e => setElapsed(e.currentTarget.currentTime)}
              onError={() => setMessage('This browser could not play the recording. You can still download it.')}
              onEnded={() => { setElapsed(duration); setPlaying(false) }} />
            <div className="record-seek">
              <Peaks asset={asset} /><div style={{ width: progress + '%' }} />
              <input type="range" min="0" max={duration} step=".01" value={Math.min(duration, elapsed)} aria-label="Playback position" aria-valuetext={clock(elapsed)}
                onChange={e => jump(e.target.valueAsNumber)} disabled={!duration}/>
            </div>
            <div className="record-times"><span>{clock(elapsed)}</span><span>{clock(duration)}</span></div>
            <div className="record-controls">
              <button aria-label="Repeat track" title="Repeat track" aria-pressed={loop} onClick={() => setLoop(!loop)}><Repeat1 size={18}/></button>
              <button aria-label="Previous track" disabled={tracks.length < 2} onClick={() => navigate(skip(-1).id, playing)}><ChevronLeft /></button>
              <button className="record-play" aria-label={playing ? 'Pause' : 'Play'} onClick={() => playing ? media.current?.pause() : play()}>{playing ? <Pause/> : <Play/>}</button>
              <button aria-label="Next track" disabled={tracks.length < 2} onClick={() => navigate(skip(1).id, playing)}><ChevronRight /></button>
              <a aria-label="Download audio" title="Download original recording" href={asset.contentUrl} download={asset.originalFileName}><Download size={18} /></a>
            </div>
            {message && <small role="alert">{message}</small>}
          </div>
        </section>
        <section className="record-guide" aria-label="Listening guide">
          <div className="record-tabs">
            {lines.length > 0 && <button aria-pressed={tab === 'Lyrics'} onClick={() => setActive('Lyrics')}>Lyrics</button>}
            {passages.length > 0 && <button aria-pressed={tab === 'Score notes'} onClick={() => setActive('Score notes')}>Score notes</button>}
            <button aria-pressed={tab === 'Tracks'} onClick={() => setActive('Tracks')}><ListMusic size={17}/>Tracks · {tracks.length}</button>
            {tab !== 'Tracks' && <button className="record-follow" aria-pressed={follow} onClick={() => setFollow(!follow)}>{follow ? 'Following' : 'Follow'}</button>}
          </div>
          {error && <p role="alert">Score unavailable. <button onClick={retry}>Try again</button></p>}
          {tab === 'Lyrics' && <>
            <small>{estimated ? 'Written lyrics · estimated timing' : 'Timed lyrics'}</small>
            <FollowList key="lyrics" index={lyric} follow={follow} onBrowse={() => setFollow(false)} items={
              lines.map((l, i) => <button key={i} className="record-lyric" aria-current={i === lyric} onClick={() => { jump(l.at); setFollow(true) }}>
                <small>{clock(l.at)}</small>{l.text || '♪'}</button>)} />
          </>}
          {tab === 'Score notes' && <FollowList key="score" index={part?.section.index ?? -1} follow={follow} onBrowse={() => setFollow(false)}
            items={passages.map(p => <Chapter key={p.index} part={p} active={p === part?.section} jump={jump} />)} />}
          {tab === 'Tracks' && <FollowList key="tracks" index={position} follow={true} onBrowse={() => {}} items={
            tracks.map((a, i) => <button key={a.id} className="record-track" aria-current={asset.id === a.id}
              onClick={() => asset.id === a.id ? play() : navigate(a.id, true)}>
              <small>{String(i + 1).padStart(2, '0')}</small><span title={a.displayName}>{trackTitle(a.notes) || a.displayName}</span><small>{clock(a.durationSeconds ?? 0)}</small>
            </button>)} />}
          {part && <ScoreLine current={part} jump={jump}/>}
          {revision && <div className="record-meta"><span>Score revision {revision.revisionNumber}</span>
            {scoreHref && <a href={scoreHref} download={asset.displayName + '.abc'}>ABC score <Download size={13}/></a>}
          </div>}
        </section>
      </div>
      {/* Closing the drawer to seek must preserve the comment and the
          moment captured when its author started typing. */}
      <div hidden={!edit || directorMode} className="record-details asset-inspector-scroll">{details}</div>
    </div>
    {picker && <ChooseCover asset={asset} assets={assets} done={onCover} close={() => setPicker(false)}/>}
  </div>
}
