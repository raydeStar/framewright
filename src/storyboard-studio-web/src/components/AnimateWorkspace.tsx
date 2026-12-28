import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Bone, Check, CircleAlert, CopyPlus, FlipHorizontal2, Images, Info, LoaderCircle, PersonStanding, Plus, Redo2, Save, Search, Trash2, TriangleAlert, Undo2, X } from 'lucide-react'
import { studioApi } from '../api'
import { closed, families, keepDraft, keyAt, LONGEST, mirrored, readDraft, seconds, withDuration, withEase, withKey, withoutKey } from '../characterMotion'
import type { CharacterClipSummary, CharacterDetail, CharacterFinding, CharacterListItem, CharacterMotionFrames, CharacterMotionReport, CharacterMotionScript, CharacterMotionSource, CharacterPart, CharacterPose, CharacterPoseResult, JobSummary, ModelGenerationReadiness, ModelPreparationEvidence, MotionEase, Triple } from '../types'
import CharacterStage, { type StageView } from './CharacterStage'
import Dialog from './Dialog'
import '../animate.css'

const words = (reason: unknown, otherwise: string) => reason instanceof Error ? reason.message : otherwise
const VIEWS: { from: StageView; label: string }[] = [
  { from: 'front', label: 'Front' }, { from: 'left', label: 'Left' }, { from: 'right', label: 'Right' }, { from: 'back', label: 'Back' }, { from: 'three-quarter', label: '¾' }, { from: 'top', label: 'Top' }]
const EASES: { ease: MotionEase; label: string }[] = [
  { ease: 'smooth', label: 'Slow out, slow in' }, { ease: 'linear', label: 'Steady' }, { ease: 'in', label: 'Speeds up' }, { ease: 'out', label: 'Slows down' }, { ease: 'hold', label: 'Holds, then snaps' }]

type Edit = { script: CharacterMotionScript; replaces?: string; saved: boolean; past: CharacterMotionScript[]; future: CharacterMotionScript[] }

/**
 * Rig & Animate: pick a character, give it a skeleton, see whether the rig
 * bends well, and make it move.
 *
 * An assistant connected over MCP works through the same service and sees the
 * same poses, measurements and pictures; whatever it saves appears here, and
 * nothing here needs one.
 */
export default function AnimateWorkspace({ characterId, onCharacter, onToast }: { characterId?: string; onCharacter: (id: string | undefined) => void; onToast: (message: string) => void }) {
  const [items, setItems] = useState<CharacterListItem[]>()
  const [error, setError] = useState<string>()
  const [query, setQuery] = useState('')
  const reload = useCallback(async () => { const next = await studioApi.characters(); setItems(next); return next }, [])
  useEffect(() => { void reload().catch(reason => setError(words(reason, 'Your characters could not be listed.'))) }, [reload])

  const cast = useMemo(() => families(items ?? []), [items])
  const shown = cast.filter(family => family.name.toLowerCase().includes(query.trim().toLowerCase()))
  const family = cast.find(entry => entry.versions.some(version => version.assetId === characterId))

  return <div className="animate-workspace" data-testid="animate-workspace">
    <aside className="animate-cast" aria-label="Characters">
      <h1>Rig &amp; Animate</h1>
      <label className="animate-search"><Search size={15} /><input type="search" placeholder="Find a character" aria-label="Find a character" value={query} onChange={event => setQuery(event.target.value)} /></label>
      {error && <p className="animate-error" role="alert"><CircleAlert size={15} />{error}</p>}
      {!items && !error && <p className="animate-quiet"><LoaderCircle size={15} className="spin" /> Looking through your models…</p>}
      {items && cast.length === 0 && <p className="animate-quiet">No 3D models here yet. Make or import a character in Assets, then come back to rig it.</p>}
      {([['Rigged', true], ['Not rigged yet', false]] as const).map(([title, rigged]) => shown.some(entry => Boolean(entry.rigged) === rigged) && <section key={title} aria-label={title}><h2>{title}</h2><ul>{shown.filter(entry => Boolean(entry.rigged) === rigged).map(entry => <li key={entry.id}><button type="button" className={entry.id === family?.id ? 'active' : ''} aria-current={entry.id === family?.id ? 'true' : undefined} data-testid="animate-character"
        onClick={() => onCharacter((entry.rigged ?? entry.working).assetId)}>
        {entry.rigged ? <PersonStanding size={18} /> : <Bone size={18} />}<span><strong>{entry.name}</strong><small>{entry.rigged?.jointCount ? `${entry.rigged.jointCount} joints` : `Version ${entry.working.revisionNumber}`}</small></span></button></li>)}</ul></section>)}
    </aside>
    {characterId && family ? <Character key={characterId} assetId={characterId} versions={family.versions} onVersion={onCharacter} onChanged={reload} onToast={onToast} />
      : <div className="animate-empty"><PersonStanding size={34} /><h2>{characterId && items ? 'That character is not here' : 'Pick a character'}</h2>
        <p>{characterId && items ? 'It may have been archived, or belong to another project.' : 'Give it a skeleton, bend it through test poses to find weak spots, then make it move by dragging its hands and feet.'}</p></div>}
  </div>
}

function Character({ assetId, versions, onVersion, onChanged, onToast }: { assetId: string; versions: CharacterListItem[]; onVersion: (id: string) => void; onChanged: () => Promise<unknown>; onToast: (message: string) => void }) {
  const [character, setCharacter] = useState<CharacterDetail>()
  const [error, setError] = useState<string>()
  const [source, setSource] = useState<CharacterMotionSource>({ pose: {} })
  const [edit, setEdit] = useState<Edit | undefined>(() => { const draft = readDraft(assetId); return draft && { ...draft, saved: false, past: [], future: [] } })
  const [motion, setMotion] = useState<CharacterMotionFrames>()
  const [report, setReport] = useState<CharacterMotionReport>()
  const [rigReport, setRigReport] = useState<CharacterMotionReport>()
  const [posed, setPosed] = useState<CharacterPoseResult>()
  const [time, setTime] = useState(0)
  const [go, setGo] = useState({ time: 0, play: false })
  const [view, setView] = useState<{ from: StageView }>({ from: 'three-quarter' })
  const [clay, setClay] = useState(false)
  const [bones, setBones] = useState(false)
  const [playing, setPlaying] = useState(false)
  const [busy, setBusy] = useState(false)
  const [sheet, setSheet] = useState<string>()
  const editing = Boolean(edit)

  const load = useCallback(async () => {
    const next = await studioApi.character(assetId)
    // Kept as one object while nothing changed, so watching for an assistant's work never reloads the 3D view.
    setCharacter(current => {
      if (!current || current.contentHash !== next.contentHash) return next
      return JSON.stringify(current) === JSON.stringify(next) ? current : { ...next, forward: current.forward, handles: current.handles, lines: current.lines }
    })
    return next
  }, [assetId])
  useEffect(() => {
    let live = true
    void load().then(found => found.humanoid ? studioApi.characterRigCheck(assetId).then(checked => { if (live) setRigReport(checked) }) : undefined)
      .catch(reason => { if (live) setError(words(reason, 'This character could not be read.')) })
    // A motion an assistant saves while this page is open turns up on its own.
    const watching = window.setInterval(() => { if (!document.hidden) void load().catch(() => undefined) }, 5000)
    return () => { live = false; window.clearInterval(watching) }
  }, [assetId, load])

  // One question at a time, and only the newest answer is kept.
  const shown: CharacterMotionSource = useMemo(() => edit ? { script: edit.script } : source, [edit, source])
  const shownKey = JSON.stringify(shown)
  const ready = Boolean(character?.humanoid)
  // Whether to play the motion being fetched, once it is here.
  const wanted = useRef<boolean | undefined>(undefined)
  useEffect(() => {
    if (!ready) return
    let live = true
    const asked = JSON.parse(shownKey) as CharacterMotionSource
    void studioApi.characterFrames(assetId, asked).then(frames => {
      if (!live) return
      setMotion(frames); setError(undefined)
      if (wanted.current !== undefined) setGo({ time: 0, play: wanted.current })
      wanted.current = undefined
    }).catch(reason => { if (live) setError(words(reason, 'That motion could not be worked out.')) })
    setReport(undefined)
    void studioApi.characterMeasure(assetId, asked).then(measured => { if (live) setReport(measured) }).catch(() => undefined)
    return () => { live = false }
  }, [assetId, ready, shownKey])

  // ---- changing a pose ----
  // Drags arrive far faster than answers. The newest waits its turn and older ones are dropped.
  const pose = useRef<CharacterPose>({})
  /** The moment that pose belongs to. Nothing is changed from a pose of some other moment. */
  const poseAt = useRef(-1)
  const waiting = useRef<{ drag?: { part: CharacterPart; to: Triple } } | undefined>(undefined)
  const asking = useRef(false)
  const settling = useRef<{ timer: number; at: number } | undefined>(undefined)
  const changes = useRef(0)
  const alive = useRef(true)
  useEffect(() => { alive.current = true; return () => { alive.current = false } }, [])

  const latest = useRef(edit)
  latest.current = edit
  const change = useCallback((script: CharacterMotionScript) => {
    const current = latest.current
    if (!current) return
    // Known at once, not at the next render: a save straight after a drag must hold that drag.
    latest.current = { ...current, script, saved: false, past: [...current.past.slice(-49), current.script], future: [] }
    setEdit(latest.current)
  }, [])

  const settle = useCallback(() => {
    const pending = settling.current
    if (!pending) return
    window.clearTimeout(pending.timer)
    settling.current = undefined
    // An answer still on its way belongs to the moment being left.
    waiting.current = undefined
    changes.current++
    if (latest.current) change(withKey(latest.current.script, pending.at, pose.current))
  }, [change])

  const pump = useCallback(async () => {
    if (asking.current) return
    const stale = (asked: number) => changes.current !== asked
    asking.current = true
    try {
      while (waiting.current && alive.current) {
        const ask = waiting.current
        waiting.current = undefined
        const asked = changes.current
        try {
          const answer = await studioApi.characterPose(assetId, { pose: pose.current, drag: ask.drag })
          // A slider moved, or the time changed, while this was away: that is newer.
          if (ask.drag && !stale(asked)) pose.current = answer.pose
          if (alive.current && !stale(asked)) { setPosed(answer); setError(undefined) }
        } catch (reason) { if (alive.current) setError(words(reason, 'That pose could not be worked out.')) }
      }
    } finally { asking.current = false }
    if (settling.current && alive.current) {
      window.clearTimeout(settling.current.timer)
      settling.current.timer = window.setTimeout(settle, 250)
    }
  }, [assetId, settle])

  const alter = useCallback((next: { pose?: CharacterPose; drag?: { part: CharacterPart; to: Triple } }) => {
    if (!latest.current || poseAt.current !== time) return
    // Drags follow one another; a slider replaces whatever was still being asked.
    if (next.pose || !settling.current) changes.current++
    if (next.pose) pose.current = next.pose
    waiting.current = { drag: next.drag }
    window.clearTimeout(settling.current?.timer)
    settling.current = { timer: window.setTimeout(() => { if (!asking.current) settle() }, 400), at: settling.current?.at ?? time }
    void pump()
  }, [pump, settle, time])

  // Stopping somewhere asks what the pose is there, in words that can be changed.
  const script = edit?.script
  useEffect(() => {
    if (!ready || !script) { setPosed(undefined); return }
    if (settling.current) return
    const asked = changes.current
    let live = true
    void studioApi.characterPose(assetId, { script, time }).then(answer => {
      if (!live || changes.current !== asked) return
      pose.current = answer.pose
      poseAt.current = time
      setPosed(answer)
    }).catch(() => undefined)
    return () => { live = false }
  }, [assetId, ready, script, time])

  useEffect(() => { if (edit) keepDraft(assetId, edit.saved ? undefined : { script: edit.script, replaces: edit.replaces }) }, [assetId, edit])

  const watch = (next: CharacterMotionSource, play: boolean) => {
    setTime(0)
    if (JSON.stringify(next) === shownKey) { setGo({ time: 0, play }); return }
    wanted.current = play
    setSource(next)
  }
  const begin = (from: CharacterMotionScript, replaces?: string, saved = false) => {
    poseAt.current = -1
    setPosed(undefined)
    setEdit({ script: from, replaces, saved, past: [], future: [] })
    setTime(0); setGo({ time: 0, play: false })
  }
  const leave = () => {
    if (latest.current && !latest.current.saved && latest.current.past.length > 0 && !window.confirm('Discard the changes that are not saved?')) return
    window.clearTimeout(settling.current?.timer); settling.current = undefined; keepDraft(assetId, undefined); setEdit(undefined); watch({ pose: {} }, false) }
  const step = (back: boolean) => {
    settle()
    poseAt.current = -1
    setEdit(current => {
      if (!current) return current
      const [from, to] = back ? [current.past, current.future] : [current.future, current.past]
      const next = from.at(-1)
      if (!next) return current
      const [taken, given] = [from.slice(0, -1), [...to, current.script]]
      return { ...current, script: next, saved: false, past: back ? taken : given, future: back ? given : taken }
    })
  }
  const save = async (asNew: boolean) => {
    settle()
    const current = latest.current
    if (!current) return
    const kept = current.script
    setBusy(true)
    try {
      const name = kept.name?.trim() ?? ''
      const asset = await studioApi.saveCharacterMotion(assetId, name, kept, asNew ? undefined : current.replaces)
      setEdit(now => now && { ...now, replaces: asset.id, saved: now.script === kept })
      setError(undefined)
      onToast(`${name} saved. It is in this character's motions, and scenes can use it.`)
      await load()
    } catch (reason) { setError(words(reason, 'That motion could not be saved.')) } finally { setBusy(false) }
  }
  const picture = async () => {
    setBusy(true)
    try {
      const drawn = URL.createObjectURL(await studioApi.characterPicture(assetId, shown, ['front', 'left', 'back'], true))
      setSheet(old => { if (old) URL.revokeObjectURL(old); return drawn })
    } catch (reason) { setError(words(reason, 'That picture could not be drawn.')) } finally { setBusy(false) }
  }
  const drag = useCallback((part: CharacterPart, to: Triple) => alter({ drag: { part, to } }), [alter])
  const rested = useCallback((at: number) => {
    settle()
    setPlaying(false)
    // Between here and the answer the motion's own frame is shown, not the pose of the moment left behind.
    if (at !== time) setPosed(undefined)
    setTime(at)
  }, [settle, time])
  const jump = (at: number) => { rested(at); setGo({ time: at, play: false }) }

  if (!character) return <div className="animate-empty">{error ? <><CircleAlert size={30} /><p role="alert">{error}</p></> : <><LoaderCircle className="spin" size={26} /><p>Reading the character…</p></>}</div>

  const key = script ? keyAt(script, time) : -1
  const poses = character.motions.filter(entry => entry.kind === 'Test pose')
  const tests = character.motions.filter(entry => entry.kind === 'Test motion')
  const active = (next: CharacterMotionSource) => !editing && JSON.stringify(next) === JSON.stringify(source) ? 'active' : ''
  const clipSource = (clip: CharacterClipSummary): CharacterMotionSource => clip.inThisModel ? { clip: clip.name } : { clip: clip.name, clipAssetId: clip.assetId }

  return <>
    <section className="animate-main" aria-label={character.name}>
      <header className="animate-header">
        <h2>{character.name}</h2>
        {versions.length > 1 && <label className="animate-version">Version <select value={assetId} onChange={event => onVersion(event.target.value)} data-testid="animate-version">{versions.map(version =>
          <option key={version.assetId} value={version.assetId}>{version.revisionNumber}{version.hasSkeleton ? ' · rigged' : ''}{version.isCurrentRevision ? ' · in use' : ''}</option>)}</select></label>}
        <div className="animate-views" role="group" aria-label="Look from">{VIEWS.map(({ from, label }) => <button key={from} type="button" className={view.from === from ? 'active' : ''} aria-pressed={view.from === from} onClick={() => setView({ from })}>{label}</button>)}</div>
        <label><input type="checkbox" checked={bones} onChange={event => setBones(event.target.checked)} /> Skeleton</label>
        <label><input type="checkbox" checked={clay} onChange={event => setClay(event.target.checked)} /> Clay</label>
      </header>
      {error && <p className="animate-error" role="alert"><CircleAlert size={15} />{error}<button type="button" className="icon-button" aria-label="Dismiss" onClick={() => setError(undefined)}><X size={14} /></button></p>}
      <CharacterStage character={character} motion={motion} still={editing ? posed?.tracks : undefined} editing={editing} clay={clay} bones={bones} view={view} go={go}
        keys={script?.keys.map(entry => entry.time)} onRest={rested} onPlay={() => { settle(); setPlaying(true) }} onDrag={drag} />
    </section>
    <aside className="animate-panel" aria-label="Rig and motion">
      {!character.isCurrentRevision && character.hasSkeleton && <RigDecision assetId={assetId} onDecided={async message => { onToast(message); await onChanged(); await load() }} />}
      {!character.hasSkeleton ? <RigMaker character={character} onRigged={async id => { await onChanged(); onVersion(id) }} onToast={onToast} />
        : !character.humanoid ? <section><h3>This skeleton is not a person's</h3><p>{character.notHumanoid}</p><p className="animate-quiet">Test poses and motion making need hips, a head, two arms and two legs. Its own clips still play in Assets and in scenes.</p></section>
        : <>
          {edit && script ? <section className="animate-editor" data-testid="motion-editor">
            <h3>{edit.replaces ? 'Changing a motion' : 'New motion'}{!edit.saved && <small> · not saved</small>}</h3>
            <div className="animate-row"><label className="animate-grow">Name<input type="text" maxLength={80} value={script.name ?? ''} placeholder="What is it?" data-testid="motion-name"
              onChange={event => setEdit(current => current && { ...current, script: { ...current.script, name: event.target.value }, saved: false })} /></label>
              <Length script={script} onChange={duration => { settle(); change(withDuration(latest.current!.script, duration)); jump(0) }} /></div>
            <p className="animate-quiet">Move the time, then drag a hand, a foot or the hips. Each change is kept as a key pose at that moment.</p>
            <div className="animate-row animate-tools">
              <button type="button" className="icon-button" aria-label="Undo" title="Undo" disabled={edit.past.length === 0} onClick={() => step(true)}><Undo2 size={16} /></button>
              <button type="button" className="icon-button" aria-label="Redo" title="Redo" disabled={edit.future.length === 0} onClick={() => step(false)}><Redo2 size={16} /></button>
              <button type="button" className="compact" title="Swap left and right" onClick={() => alter({ pose: mirrored(pose.current) })}><FlipHorizontal2 size={15} />Mirror</button>
              {key < 0 ? <button type="button" className="compact" data-testid="motion-add-key" onClick={() => alter({ pose: pose.current })}><Plus size={15} />Key here</button>
                : <button type="button" className="compact" disabled={script.keys.length < 2} onClick={() => { settle(); change(withoutKey(latest.current!.script, time)) }}><Trash2 size={15} />Remove key</button>}
              <label><input type="checkbox" checked={script.loop} onChange={event => { settle(); change(event.target.checked ? closed(latest.current!.script) : { ...latest.current!.script, loop: false }) }} /> Loops</label>
            </div>
            <p className="animate-keyline" data-testid="motion-key">{key >= 0 ? <>Key {key + 1} of {script.keys.length}, at {seconds(script.keys[key].time)}{key < script.keys.length - 1 && <> · then <select aria-label="How it moves to the next key" value={script.keys[key].ease ?? 'smooth'} onChange={event => { settle(); change(withEase(latest.current!.script, time, event.target.value as MotionEase)) }}>{EASES.map(({ ease, label }) => <option key={ease} value={ease}>{label}</option>)}</select></>}</>
              : <>Between keys, at {seconds(time)}</>}</p>
            {posed && posed.notes.length > 0 && <ul className="animate-findings">{posed.notes.map(note => <li key={note} className="watch"><TriangleAlert size={14} /><span>{note}</span></li>)}</ul>}
            <Body pose={pose.current} still={!playing} onChange={next => alter({ pose: next })} />
            <div className="animate-row animate-save">
              <button type="button" className="primary" data-testid="motion-save" disabled={busy || !script.name?.trim() || edit.saved} onClick={() => void save(false)}><Save size={15} />{edit.saved ? 'Saved' : edit.replaces ? 'Save new version' : 'Save motion'}</button>
              {edit.replaces && !edit.saved && <button type="button" className="secondary" disabled={busy || !script.name?.trim()} onClick={() => void save(true)}><CopyPlus size={15} />Save as another</button>}
              <button type="button" className="secondary" data-testid="motion-leave" onClick={leave}>{edit.saved ? 'Close' : 'Discard'}</button>
            </div>
          </section>
          : <>
            <section><h3>Test poses</h3><div className="animate-chips">
              <button type="button" className={active({ pose: {} })} onClick={() => watch({ pose: {} }, false)}>At rest</button>
              {poses.map(entry => <button key={entry.id} type="button" title={entry.description} className={active({ motion: entry.id })} data-testid={`pose-${entry.id}`} onClick={() => watch({ motion: entry.id }, false)}>{entry.name}</button>)}</div></section>
            <section><h3>Motions</h3><ul className="animate-motions">
              {tests.map(entry => <li key={entry.id}><button type="button" title={entry.description} className={active({ motion: entry.id })} data-testid={`motion-${entry.id}`} onClick={() => watch({ motion: entry.id }, true)}><span>{entry.name}</span><small>Test · {seconds(entry.duration)}</small></button>
                <button type="button" className="compact" onClick={() => void studioApi.characterMotion(entry.id).then(found => begin({ ...found, name: `${entry.name} copy` })).catch(reason => setError(words(reason, 'That motion could not be copied.')))}>Copy</button></li>)}
              {character.clips.map(clip => <li key={`${clip.assetId}:${clip.name}`} data-testid="saved-motion"><button type="button" disabled={!clip.supported} title={clip.supported ? undefined : clip.findings.join(' ')} className={active(clipSource(clip))} onClick={() => watch(clipSource(clip), true)}><span>{clip.name}</span><small>{clip.madeBy?.includes('assistant') ? 'Made by the assistant' : clip.madeBy ? 'Made here' : clip.inThisModel ? 'In this model' : 'From the library'} · {seconds(clip.duration)}</small></button>
                {clip.script && <button type="button" className="compact" onClick={() => begin({ ...clip.script!, name: clip.name }, clip.assetId, true)}>Edit</button>}</li>)}</ul>
              <button type="button" className="primary" data-testid="motion-new" onClick={() => begin({ name: '', duration: 2, loop: false, keys: [{ time: 0, pose: {} }] })}><Plus size={15} />Make a motion</button></section>
          </>}
          <section data-testid="motion-check"><h3>Motion check</h3>
            {!report ? <p className="animate-quiet">Measuring…</p> : <Findings report={report} clean="Nothing slides, sinks, jumps or bends the wrong way." onGo={jump} />}
            <button type="button" className="secondary" disabled={busy} data-testid="character-sheet" onClick={() => void picture()}><Images size={15} />Picture sheet</button></section>
          {!editing && <section data-testid="rig-check"><h3>Rig check</h3>{!rigReport ? <p className="animate-quiet">Bending it through every test pose…</p>
            : <Findings report={rigReport} clean="It stands straight and nothing tears in any test pose." onPose={name => { const found = poses.find(entry => entry.name === name); if (found) watch({ motion: found.id }, false) }} />}
            <p className="animate-quiet">{character.heightMetres.toFixed(2)} m tall · {character.animationReady ? character.profileName : 'not a skeleton scenes know by name'}</p></section>}
        </>}
    </aside>
    {sheet && <Dialog labelledBy="animate-sheet-title" onClose={() => { URL.revokeObjectURL(sheet); setSheet(undefined) }}><div className="animate-sheet"><header><h2 id="animate-sheet-title">Picture sheet</h2><button type="button" className="icon-button" aria-label="Close" onClick={() => { URL.revokeObjectURL(sheet); setSheet(undefined) }}><X size={17} /></button></header>
      <img src={sheet} alt={`${character.name} from the front, left and back`} data-testid="sheet-image" /><p className="animate-quiet">Its left limbs are warm and its right limbs are cool. Red is surface stretched to more than twice its length.</p></div></Dialog>}
  </>
}

function Findings({ report, clean, onGo, onPose }: { report: CharacterMotionReport; clean: string; onGo?: (time: number) => void; onPose?: (name: string) => void }) {
  const [all, setAll] = useState(false)
  const real = report.findings.filter(finding => finding.level !== 'info')
  const listed = all ? report.findings : report.findings.slice(0, 5)
  const line = (finding: CharacterFinding) => {
    const amount = finding.amount != null && finding.unit !== 'faces' ? ` ${Number(finding.amount.toFixed(1))} ${finding.unit ?? ''}` : ''
    const at = finding.from != null && (finding.to ?? 0) > 0 ? ` ${seconds(finding.from)}` : ''
    return <><span>{finding.what}{amount && <b>{amount}</b>}</span>{at && <small>{at}</small>}</>
  }
  return <>
    {real.length === 0 && <p className="animate-clean"><Check size={15} />{clean}</p>}
    {report.findings.length > 0 && <ul className="animate-findings">{listed.map((finding, index) => {
      const pose = finding.what.includes(':') ? finding.what.slice(0, finding.what.indexOf(':')) : undefined
      const press = onGo && finding.from != null ? () => onGo(finding.from!) : onPose && pose ? () => onPose(pose) : undefined
      const icon = finding.level === 'problem' ? <CircleAlert size={14} aria-label="Problem" /> : finding.level === 'watch' ? <TriangleAlert size={14} aria-label="Worth a look" /> : <Info size={14} aria-label="Note" />
      return <li key={index} className={finding.level}>{press ? <button type="button" onClick={press}>{icon}{line(finding)}</button> : <>{icon}{line(finding)}</>}</li>
    })}</ul>}
    {report.findings.length > 5 && <button type="button" className="compact" onClick={() => setAll(value => !value)}>{all ? 'Show fewer' : `Show all ${report.findings.length}`}</button>}
  </>
}

/** Typed freely and taken when the artist leaves the box, so "12" is never read as "1" on the way. */
function Length({ script, onChange }: { script: CharacterMotionScript; onChange: (duration: number) => void }) {
  const [text, setText] = useState(String(script.duration))
  useEffect(() => setText(String(Number(script.duration.toFixed(2)))), [script.duration])
  const take = () => { const value = Number(text); if (Number.isFinite(value) && value > 0 && Math.abs(value - script.duration) > 0.001) onChange(value); else setText(String(Number(script.duration.toFixed(2)))) }
  return <label>Seconds<input type="number" min={0.2} max={LONGEST} step={0.1} value={text} data-testid="motion-length" onChange={event => setText(event.target.value)} onBlur={take} onKeyDown={event => { if (event.key === 'Enter') take() }} /></label>
}

type Dial = { label: string; min: number; max: number; step: number; read: (pose: CharacterPose) => number; write: (pose: CharacterPose, value: number) => CharacterPose; ends: [string, string] }
const triple = (field: 'hips' | 'hipsTurn' | 'spine' | 'head', index: number) => ({
  read: (pose: CharacterPose) => pose[field]?.[index] ?? 0,
  write: (pose: CharacterPose, value: number): CharacterPose => ({ ...pose, [field]: [0, 1, 2].map(at => at === index ? value : pose[field]?.[at] ?? 0) as Triple }),
})
const curl = (field: 'leftArm' | 'rightArm') => ({ read: (pose: CharacterPose) => pose[field]?.curl ?? 0, write: (pose: CharacterPose, value: number): CharacterPose => ({ ...pose, [field]: { ...pose[field], curl: value } }) })
const leg = (field: 'leftLeg' | 'rightLeg', of: 'pitch' | 'kneeOut') => ({ read: (pose: CharacterPose) => pose[field]?.[of] ?? 0, write: (pose: CharacterPose, value: number): CharacterPose => ({ ...pose, [field]: { ...pose[field], [of]: value } }) })
const DIALS: { group: string; dials: Dial[] }[] = [
  { group: 'Hips', dials: [
    { label: 'Height', min: -0.7, max: 0.3, step: 0.01, ends: ['lower', 'higher'], ...triple('hips', 1) }, { label: 'Forward', min: -0.6, max: 0.6, step: 0.01, ends: ['back', 'forward'], ...triple('hips', 2) }, { label: 'Side', min: -0.6, max: 0.6, step: 0.01, ends: ['their right', 'their left'], ...triple('hips', 0) },
    { label: 'Lean', min: -45, max: 90, step: 1, ends: ['back', 'forward'], ...triple('hipsTurn', 0) }, { label: 'Turn', min: -180, max: 180, step: 1, ends: ['right', 'left'], ...triple('hipsTurn', 1) }, { label: 'Tilt', min: -40, max: 40, step: 1, ends: ['right', 'left'], ...triple('hipsTurn', 2) }] },
  { group: 'Back', dials: [{ label: 'Lean', min: -40, max: 80, step: 1, ends: ['back', 'forward'], ...triple('spine', 0) }, { label: 'Turn', min: -80, max: 80, step: 1, ends: ['right', 'left'], ...triple('spine', 1) }, { label: 'Tilt', min: -45, max: 45, step: 1, ends: ['right', 'left'], ...triple('spine', 2) }] },
  { group: 'Head', dials: [{ label: 'Nod', min: -50, max: 50, step: 1, ends: ['up', 'down'], ...triple('head', 0) }, { label: 'Turn', min: -80, max: 80, step: 1, ends: ['right', 'left'], ...triple('head', 1) }, { label: 'Tilt', min: -40, max: 40, step: 1, ends: ['right', 'left'], ...triple('head', 2) }] },
  { group: 'Hands and feet', dials: [{ label: 'Left fist', min: 0, max: 1, step: 0.05, ends: ['open', 'closed'], ...curl('leftArm') }, { label: 'Right fist', min: 0, max: 1, step: 0.05, ends: ['open', 'closed'], ...curl('rightArm') },
    { label: 'Left foot', min: -60, max: 40, step: 1, ends: ['on its toes', 'on its heel'], ...leg('leftLeg', 'pitch') }, { label: 'Right foot', min: -60, max: 40, step: 1, ends: ['on its toes', 'on its heel'], ...leg('rightLeg', 'pitch') },
    { label: 'Left knee', min: -30, max: 70, step: 1, ends: ['in', 'out'], ...leg('leftLeg', 'kneeOut') }, { label: 'Right knee', min: -30, max: 70, step: 1, ends: ['in', 'out'], ...leg('rightLeg', 'kneeOut') }] },
]

function Body({ pose, still, onChange }: { pose: CharacterPose; still: boolean; onChange: (pose: CharacterPose) => void }) {
  return <fieldset className="animate-body" disabled={!still}>{DIALS.map(({ group, dials }, index) => <details key={group} open={index === 0}><summary>{group}</summary>{dials.map(dial => {
    const value = dial.read(pose)
    return <label key={dial.label}><span>{dial.label}</span><input type="range" min={dial.min} max={dial.max} step={dial.step} value={Math.min(dial.max, Math.max(dial.min, value))} aria-label={`${group}: ${dial.label}, ${dial.ends[0]} to ${dial.ends[1]}`} title={`${dial.ends[0]} to ${dial.ends[1]}`}
      onChange={event => onChange(dial.write(pose, Number(event.target.value)))} /><output>{Number(value.toFixed(2))}</output></label>
  })}</details>)}</fieldset>
}

/** A model with no skeleton, and the way to give it one: the compiler's own humanoid route, started by the artist. */
function RigMaker({ character, onRigged, onToast }: { character: CharacterDetail; onRigged: (assetId: string) => Promise<void>; onToast: (message: string) => void }) {
  const [readiness, setReadiness] = useState<ModelGenerationReadiness | null>()
  const [job, setJob] = useState<JobSummary>()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  const done = useRef(onRigged)
  done.current = onRigged
  useEffect(() => { let live = true; studioApi.modelRigReadiness().then(answer => { if (live) setReadiness(answer) }).catch(() => { if (live) setReadiness(null) }); return () => { live = false } }, [])
  const running = job?.state === 'Queued' || job?.state === 'Running'
  const jobId = job?.id
  useEffect(() => {
    if (!running || !jobId) return
    const timer = window.setInterval(() => {
      void studioApi.job(jobId).then(async seen => {
        if (seen.state === 'Completed') {
          window.clearInterval(timer)
          const made = await studioApi.preparationEvidence(jobId)
          if (made.derivativeAssetId) { await done.current(made.derivativeAssetId); return }
        }
        setJob(seen)
      }).catch(() => undefined)
    }, 1500)
    return () => window.clearInterval(timer)
  }, [jobId, running])
  const rig = async () => {
    setBusy(true); setError(undefined)
    try {
      const queued = await studioApi.rigModel(character.assetId, `${character.name} (rigged)`)
      setJob(queued)
      onToast(`Rigging ${character.name}. It keeps going if you leave this page.`)
    } catch (reason) { setError(words(reason, 'That rig could not be started.')) } finally { setBusy(false) }
  }
  return <section data-testid="rig-maker"><h3>Give it a skeleton</h3>
    <p>Framewright finds the joints of one standing, person-shaped character and builds a skeleton inside it. It suits an A or T pose with the arms clear of the body. The result is a new version for you to check; this one stays as it is.</p>
    {readiness === undefined ? <p className="animate-quiet">Checking the rigging tools…</p>
      : readiness?.canRun ? <button type="button" className="primary" data-testid="rig-start" disabled={busy || running} onClick={() => void rig()}>{running ? <LoaderCircle size={15} className="spin" /> : <Bone size={15} />}{running ? 'Rigging…' : 'Rig this character'}</button>
      : <p className="animate-error"><CircleAlert size={15} />{readiness?.detail ?? 'The rigging tools could not be reached.'} You can set them up in Settings.</p>}
    {running && job && <p className="animate-quiet" role="status">{job.phase}</p>}
    {job?.state === 'Failed' && <p className="animate-error" role="alert"><CircleAlert size={15} />{job.error ?? 'The rig could not be made.'}</p>}
    {error && <p className="animate-error" role="alert"><CircleAlert size={15} />{error}</p>}
  </section>
}

/** A rig nobody has judged yet. Accepting is what puts it to use; the older version is kept either way. */
function RigDecision({ assetId, onDecided }: { assetId: string; onDecided: (message: string) => Promise<void> }) {
  const [evidence, setEvidence] = useState<ModelPreparationEvidence>()
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  useEffect(() => { let live = true; studioApi.assetPreparationEvidence(assetId).then(found => { if (live) setEvidence(found) }).catch(() => undefined); return () => { live = false } }, [assetId])
  if (!evidence) return null
  const decide = async (accepted: boolean) => {
    setBusy(true); setError(undefined)
    try {
      await studioApi.setPreparationAcceptance(assetId, accepted, note)
      await onDecided(accepted ? 'This version is now the one in use.' : 'Refused, and your reason was kept.')
    } catch (reason) { setError(words(reason, 'That could not be recorded.')) } finally { setBusy(false) }
  }
  return <section className="animate-decision" data-testid="rig-decision"><h3>Is this rig good?</h3>
    <p>Look through the test poses first. This version is not in use until you say so.</p>
    <label>What did you see?<input type="text" value={note} onChange={event => setNote(event.target.value)} placeholder="Needed only when refusing" /></label>
    <div className="animate-row"><button type="button" className="primary" disabled={busy} data-testid="rig-accept" onClick={() => void decide(true)}><Check size={15} />Use this rig</button>
      <button type="button" className="secondary" disabled={busy || !note.trim()} onClick={() => void decide(false)}><X size={15} />Refuse</button></div>
    {error && <p className="animate-error" role="alert"><CircleAlert size={15} />{error}</p>}
  </section>
}
