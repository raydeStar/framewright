import { useCallback, useEffect, useMemo, useReducer, useRef, useState } from 'react'
import { Bone, Check, CircleAlert, CopyPlus, Crosshair, FlipHorizontal2, Images, Info, LoaderCircle, MessageSquareWarning, PersonStanding, Plus, Redo2, RotateCcw, Save, Search, Trash2, TriangleAlert, Undo2, X, ZoomIn } from 'lucide-react'
import { studioApi } from '../api'
import { betweenFeet, closed, families, keepDraft, keyAt, LONGEST, mirrored, readDraft, seconds, withDuration, withEase, withoutKey } from '../characterMotion'
import { changed, keepAsked, keepJoints, movedBy, NOTHING_MOVED, otherSide, placed, readAsked, readJoints, redone, samePlaces, undone, without, type JointHistory, type Places } from '../jointEdits'
import { MotionEdits } from '../motionEdits'
import type { CharacterClipSummary, CharacterDetail, CharacterFinding, CharacterListItem, CharacterMotionFrames, CharacterMotionReport, CharacterMotionScript, CharacterMotionSource, CharacterNote, CharacterPart, CharacterPose, CharacterRepair, JobSummary, ModelGenerationReadiness, ModelPreparationEvidence, MotionEase, Triple } from '../types'
import CharacterStage, { type StageLook, type StageView } from './CharacterStage'
import Dialog from './Dialog'
import '../animate.css'

const words = (reason: unknown, otherwise: string) => reason instanceof Error ? reason.message : otherwise
const VIEWS: { from: StageView; label: string }[] = [
  { from: 'front', label: 'Front' }, { from: 'left', label: 'Left' }, { from: 'right', label: 'Right' }, { from: 'back', label: 'Back' }, { from: 'three-quarter', label: '¾' }, { from: 'top', label: 'Top' }]
const EASES: { ease: MotionEase; label: string }[] = [
  { ease: 'smooth', label: 'Slow out, slow in' }, { ease: 'linear', label: 'Steady' }, { ease: 'in', label: 'Speeds up' }, { ease: 'out', label: 'Slows down' }, { ease: 'hold', label: 'Holds, then snaps' }]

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
  // A note about another version, to be shown once that version is open.
  const [recalled, setRecalled] = useState<CharacterNote>()
  const reload = useCallback(async () => { const next = await studioApi.characters(); setItems(next); return next }, [])
  // Listed again on each choice: a rig may have been finished, or a model made, since the last one.
  useEffect(() => { void reload().catch(reason => setError(words(reason, 'Your characters could not be listed.'))) }, [characterId, reload])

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
    {characterId && family ? <Character key={characterId} assetId={characterId} versions={family.versions} onVersion={onCharacter} onChanged={reload} onToast={onToast}
      recalled={recalled} onRecall={setRecalled} />
      : <div className="animate-empty"><PersonStanding size={34} /><h2>{characterId && items ? 'That character is not here' : 'Pick a character'}</h2>
        <p>{characterId && items ? 'It may have been archived, or belong to another project.' : 'Give it a skeleton, bend it through test poses to find weak spots, then make it move by dragging its hands and feet.'}</p></div>}
  </div>
}

interface CharacterProps {
  assetId: string; versions: CharacterListItem[]; onVersion: (id: string) => void; onChanged: () => Promise<unknown>; onToast: (message: string) => void
  recalled?: CharacterNote; onRecall: (note: CharacterNote | undefined) => void
}

function Character({ assetId, versions, onVersion, onChanged, onToast, recalled, onRecall }: CharacterProps) {
  const [character, setCharacter] = useState<CharacterDetail>()
  const [error, setError] = useState<string>()
  const [source, setSource] = useState<CharacterMotionSource>({ pose: {} })
  const [motion, setMotion] = useState<CharacterMotionFrames>()
  const [report, setReport] = useState<CharacterMotionReport>()
  const [rigReport, setRigReport] = useState<CharacterMotionReport>()
  const [go, setGo] = useState({ time: 0, play: false })
  const [view, setView] = useState<StageLook>({ from: 'three-quarter' })
  const orbit = useRef({ yaw: 0, pitch: 0 })
  const moment = useRef(0)
  const [notes, setNotes] = useState<CharacterNote[]>([])
  const [writing, setWriting] = useState<Seen>()
  const [joints, setJoints] = useState<JointHistory>()
  const [joint, setJoint] = useState('leftLowerLeg')
  const [both, setBoth] = useState(true)
  const [centred, setCentred] = useState(true)
  const [clay, setClay] = useState(false)
  const [bones, setBones] = useState(false)
  const [playing, setPlaying] = useState(false)
  const [busy, setBusy] = useState(false)
  const [sheet, setSheet] = useState<string>()
  const [, redraw] = useReducer((count: number) => count + 1, 0)
  const [edits] = useState(() => new MotionEdits({
    solve: (pose, drag) => studioApi.characterPose(assetId, { pose, drag }),
    read: (script, time) => studioApi.characterPose(assetId, { script, time }),
    changed: redraw, keep: draft => keepDraft(assetId, draft),
    failed: reason => setError(words(reason, 'That pose could not be worked out.')),
  }))
  const { edit, time, posed } = edits
  const editing = Boolean(edit)
  // Followed here and not beside the button that started it: the rig finishes whatever the artist has gone on to do,
  // and is offered, so nothing half written or half moved is taken away by it. A first skeleton with nothing under way just opens.
  const rigging = useRigJob(character?.rigJobId, async id => {
    await onChanged()
    if (character?.hasSkeleton === false && !writing) onVersion(id)
  })

  const load = useCallback(async () => {
    const next = await studioApi.character(assetId)
    // Kept as one object while nothing changed, so watching for an assistant's work never reloads the 3D view.
    setCharacter(current => {
      if (!current || current.contentHash !== next.contentHash) return next
      return JSON.stringify(current) === JSON.stringify(next) ? current : { ...next, forward: current.forward, handles: current.handles, lines: current.lines }
    })
    const said = await studioApi.characterNotes(assetId)
    setNotes(current => JSON.stringify(current) === JSON.stringify(said) ? current : said)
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
  // Where to go in one motion, once it is here. An earlier motion that arrives first is not the one meant.
  const wanted = useRef<{ motion: string; time: number; play: boolean } | undefined>(undefined)
  useEffect(() => {
    if (!ready) return
    let live = true
    const asked = JSON.parse(shownKey) as CharacterMotionSource
    void studioApi.characterFrames(assetId, asked).then(frames => {
      if (!live) return
      setMotion(frames); setError(undefined)
      if (wanted.current?.motion !== shownKey) return
      setGo({ time: wanted.current.time, play: wanted.current.play })
      wanted.current = undefined
    }).catch(reason => { if (live) setError(words(reason, 'That motion could not be worked out.')) })
    setReport(undefined)
    void studioApi.characterMeasure(assetId, asked).then(measured => { if (live) setReport(measured) }).catch(() => undefined)
    return () => { live = false }
  }, [assetId, ready, shownKey])

  // Unsaved work from an earlier visit comes back; leaving finishes whatever was still being dragged.
  useEffect(() => {
    if (!ready) return
    const draft = readDraft(assetId)
    if (draft && !edits.edit) edits.open(draft.script, { replaces: draft.replaces, restored: true })
    return () => void edits.settle()
  }, [assetId, edits, ready])

  const watch = (next: CharacterMotionSource, play: boolean, time = 0) => {
    setJoints(undefined)
    const motion = JSON.stringify(next)
    if (motion === shownKey) { setGo({ time, play }); return }
    wanted.current = { motion, time, play }
    setSource(next)
  }
  /** Opens the joints as they were left. A suggestion is one more step on top of them, so Undo gives the artist's own back. */
  const fix = (suggested?: Places) => {
    setGo({ time: 0, play: false })
    setPlaying(false)
    const own = joints ?? changed(NOTHING_MOVED, readJoints(assetId) ?? {}, true)
    setJoints(suggested ? changed(own, { ...own.places, ...suggested }, true) : own)
  }
  // Placed joints stay with the version they were placed on, also after a rig was made from them: a second try starts from the first.
  const placing = joints?.places
  useEffect(() => { if (placing) keepJoints(assetId, placing) }, [assetId, placing])
  const { unrigged, ready: newRig } = useRigNews(assetId, versions, joints?.places, rigging.running)
  const repair = useRepair(character, rigging, onToast)
  const onMove = useCallback((role: string, to: Triple, settled: boolean) => {
    if (character) setJoints(current => current && changed(current, placed(character.repair?.joints ?? [], current.before ?? current.places, role, to, both, character.forward), settled))
  }, [both, character])

  // What was just asked for opens at the top, so a panel scrolled down goes there.
  const panel = useRef<HTMLElement>(null)
  const [fixing, noting] = [Boolean(joints), Boolean(writing)]
  useEffect(() => { if (fixing || noting) panel.current?.scrollTo({ top: 0 }) }, [fixing, noting])

  /** What a note keeps: exactly what is on screen as the artist starts writing. */
  const speak = () => {
    // A motion still on its way is not on screen yet; it will open where it was going to, and wait there.
    if (wanted.current) wanted.current.play = false
    const at = wanted.current?.time ?? moment.current
    jump(at)
    setWriting({ source: ready && !joints ? shown : undefined, time: ready && !joints ? at : undefined, viewYaw: orbit.current.yaw, viewPitch: orbit.current.pitch })
  }
  const recall = (note: CharacterNote) => {
    if (note.assetId !== assetId) { onRecall(note); onVersion(note.assetId); return }
    if (edits.unsaved && !window.confirm('Discard the changes that are not saved?')) return
    if (edits.edit) edits.discard()
    if (ready) watch(note.context.source ?? { pose: {} }, false, note.context.time ?? 0)
    if (note.viewYaw != null && note.viewPitch != null) setView({ yaw: note.viewYaw, pitch: note.viewPitch })
    if (note.context.joints && character?.repair?.joints.length) { fix(note.context.joints); setJoint(Object.keys(note.context.joints)[0]) }
    else if (note.context.part) setJoint(note.context.part)
  }
  const remind = useRef(recall)
  remind.current = recall
  useEffect(() => {
    if (!character || recalled?.assetId !== assetId) return
    onRecall(undefined)
    remind.current(recalled)
  }, [assetId, character, onRecall, recalled])
  const begin = (from: CharacterMotionScript, replaces?: string, saved = false) => {
    edits.open(from, { replaces, saved })
    setGo({ time: 0, play: false })
  }
  const leave = () => {
    if (edits.unsaved && !window.confirm('Discard the changes that are not saved?')) return
    edits.discard()
    watch({ pose: {} }, false)
  }
  const save = async (asAnother: boolean) => {
    setBusy(true)
    try {
      const name = edits.edit?.script.name?.trim() ?? ''
      if (!await edits.save((made, replaces) => studioApi.saveCharacterMotion(assetId, name, made, replaces), asAnother)) return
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
  const drag = useCallback((part: CharacterPart, to: Triple) => edits.drag(part, to), [edits])
  const rested = useCallback((at: number) => { setPlaying(false); edits.moveTo(at) }, [edits])
  const jump = (at: number) => { rested(at); setGo({ time: at, play: false }) }
  const played = useCallback(() => { void edits.settle(); setPlaying(true) }, [edits])
  const reshape = (change: (script: CharacterMotionScript) => CharacterMotionScript) => void edits.reshape(change)
  const script = edit?.script

  if (!character) return <div className="animate-empty">{error ? <><CircleAlert size={30} /><p role="alert">{error}</p></> : <><LoaderCircle className="spin" size={26} /><p>Reading the character…</p></>}</div>

  const key = script ? keyAt(script, time) : -1
  const poses = character.motions.filter(entry => entry.kind === 'Test pose')
  // The ones to use come before the ones that only look for faults.
  const carried = ['Stock motion', 'Test motion'].flatMap(kind => character.motions.filter(entry => entry.kind === kind))
  const active = (next: CharacterMotionSource) => !editing && !joints && JSON.stringify(next) === JSON.stringify(source) ? 'active' : ''
  const clipSource = (clip: CharacterClipSummary): CharacterMotionSource => clip.inThisModel ? { clip: clip.name } : { clip: clip.name, clipAssetId: clip.assetId }

  return <>
    <section className="animate-main" aria-label={character.name}>
      <header className="animate-header">
        <h2>{character.name}</h2>
        {versions.length > 1 && <label className="animate-version">Version <select value={assetId} onChange={event => onVersion(event.target.value)} data-testid="animate-version">{versions.map(version =>
          <option key={version.assetId} value={version.assetId}>{version.revisionNumber}{version.hasSkeleton ? ' · rigged' : ''}{version.isCurrentRevision ? ' · in use' : ''}</option>)}</select></label>}
        <div className="animate-views" role="group" aria-label="Look from">{VIEWS.map(({ from, label }) => <button key={from} type="button" className={'from' in view && view.from === from ? 'active' : ''} aria-pressed={'from' in view && view.from === from} onClick={() => setView({ from })}>{label}</button>)}</div>
        <label><input type="checkbox" checked={bones} onChange={event => setBones(event.target.checked)} /> Skeleton</label>
        <label><input type="checkbox" checked={clay} onChange={event => setClay(event.target.checked)} /> Clay</label>
        <button type="button" className="secondary animate-wrong" data-testid="note-write" onClick={speak}><MessageSquareWarning size={16} />Something's wrong</button>
      </header>
      {error && <p className="animate-error" role="alert"><CircleAlert size={15} />{error}<button type="button" className="icon-button" aria-label="Dismiss" onClick={() => setError(undefined)}><X size={14} /></button></p>}
      <CharacterStage character={character} motion={joints ? undefined : motion} still={editing ? posed?.tracks : undefined} editing={editing} clay={clay} bones={bones} view={view} orbit={orbit} moment={moment} go={go}
        fixing={joints && character.repair ? { joints: character.repair.joints, places: joints.places, selected: joint, centred, onPick: setJoint, onMove } : undefined}
        keys={script?.keys.map(entry => entry.time)} onRest={rested} onPlay={played} onDrag={drag} />
    </section>
    <aside ref={panel} className="animate-panel" aria-label="Rig and motion">
      {/* Whatever became of a rig stays in sight, however far down the panel the button that asked for it is. */}
      <div className="animate-news">
        {character.hasSkeleton && rigging.said && <section className="animate-decision" data-testid="rig-progress">{rigging.running && <h3><LoaderCircle size={15} className="spin" /> Making a new rig</h3>}{rigging.status}</section>}
        {newRig && <section className="animate-decision" data-testid="rig-made" role="status"><h3>Version {newRig.revisionNumber} is ready</h3>
          <p>It is a new rig of this character. It is not in use until you have looked at it and said so.</p>
          <button type="button" className="primary" onClick={() => onVersion(newRig.assetId)}>Open version {newRig.revisionNumber}</button></section>}
        {unrigged && !joints && character.repair && !character.repair.problem && <section className="animate-decision" data-testid="joints-waiting" role="status">
          <p>{jointsMoved(unrigged)} This character moves the same as before until you make a rig with them.</p>
          <div className="animate-row">{repair.readiness?.canRun && repair.readiness.rigTakesJoints && <button type="button" className="primary" data-testid="joints-waiting-rig" disabled={repair.busy} onClick={() => void repair.rig(unrigged)}><Bone size={15} />Make a rig with these joints</button>}
            <button type="button" className="secondary" data-testid="joints-waiting-look" disabled={editing} title={editing ? 'Close the motion you are making first' : undefined} onClick={() => fix()}>Look at them</button></div></section>}
      </div>
      {writing && <NoteWriter seen={writing} character={character} onClose={() => setWriting(undefined)} onSaved={async () => { setWriting(undefined); onToast('Kept with this version, where it was seen.'); await load() }} />}
      {!character.isCurrentRevision && character.hasSkeleton && <RigDecision assetId={assetId} onDecided={async message => { onToast(message); await onChanged(); await load() }} />}
      {!character.hasSkeleton ? <RigMaker character={character} rigging={rigging} onToast={onToast} />
        : !character.humanoid ? <section><h3>This skeleton is not a person's</h3><p>{character.notHumanoid}</p><p className="animate-quiet">Test poses and motion making need hips, a head, two arms and two legs. Its own clips still play in Assets and in scenes.</p></section>
        : joints ? <JointFixer character={character} history={joints} joint={joint} both={both} centred={centred} onJoint={setJoint} onBoth={setBoth} onCentred={setCentred} onNear={() => setView({ near: joint })}
            onHistory={setJoints} />
        : <>
          {edit && script ? <section className="animate-editor" data-testid="motion-editor">
            <h3>{edit.replaces ? 'Changing a motion' : 'New motion'}{!edit.saved && <small> · not saved</small>}</h3>
            <div className="animate-row"><label className="animate-grow">Name<input type="text" maxLength={80} value={script.name ?? ''} placeholder="What is it?" data-testid="motion-name"
              onChange={event => edits.rename(event.target.value)} /></label>
              <Length script={script} onChange={duration => { jump(0); reshape(from => withDuration(from, duration)) }} /></div>
            <p className="animate-quiet">Move the time, then drag a hand, a foot or the hips. Each change is kept as a key pose at that moment.</p>
            <div className="animate-row animate-tools">
              <button type="button" className="icon-button" aria-label="Undo" title="Undo" disabled={edit.past.length === 0} onClick={() => void edits.undo()}><Undo2 size={16} /></button>
              <button type="button" className="icon-button" aria-label="Redo" title="Redo" disabled={edit.future.length === 0} onClick={() => void edits.redo()}><Redo2 size={16} /></button>
              <button type="button" className="compact" title="Swap left and right" onClick={() => edits.turn(mirrored)}><FlipHorizontal2 size={15} />Mirror</button>
              {key < 0 ? <button type="button" className="compact" data-testid="motion-add-key" onClick={() => edits.turn(pose => pose)}><Plus size={15} />Key here</button>
                : <button type="button" className="compact" disabled={script.keys.length < 2} onClick={() => reshape(from => withoutKey(from, time))}><Trash2 size={15} />Remove key</button>}
              <label><input type="checkbox" checked={script.loop} onChange={event => { const loops = event.target.checked; reshape(from => loops ? closed(from) : { ...from, loop: false }) }} /> Loops</label>
            </div>
            <p className="animate-keyline" data-testid="motion-key">{key >= 0 ? <>Key {key + 1} of {script.keys.length}, at {seconds(script.keys[key].time)}{key < script.keys.length - 1 && <> · then <select aria-label="How it moves to the next key" value={script.keys[key].ease ?? 'smooth'} onChange={event => { const ease = event.target.value as MotionEase; reshape(from => withEase(from, time, ease)) }}>{EASES.map(({ ease, label }) => <option key={ease} value={ease}>{label}</option>)}</select></>}</>
              : <>Between keys, at {seconds(time)}</>}</p>
            {posed && posed.notes.length > 0 && <ul className="animate-findings">{posed.notes.map(note => <li key={note} className="watch"><TriangleAlert size={14} /><span>{note}</span></li>)}</ul>}
            <Body pose={edits.pose} still={!playing} onChange={change => edits.turn(change)} />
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
              {carried.map(entry => <li key={entry.id}><button type="button" title={entry.description} className={active({ motion: entry.id })} data-testid={`motion-${entry.id}`} onClick={() => watch({ motion: entry.id }, true)}><span>{entry.name}</span><small>{entry.kind === 'Test motion' ? 'Test' : 'Stock'} · {seconds(entry.duration)}</small></button>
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
      {character.hasSkeleton && character.repair && (!editing || joints) && <RigRepair repair={character.repair} places={joints?.places} unrigged={Boolean(unrigged)} ready={newRig} running={rigging.running} making={repair} onFix={() => fix()} onVersion={onVersion}
        onClose={() => { watch({ pose: {} }, false) }} />}
      <Notes notes={notes} assetId={assetId} character={character} onShow={recall} onDone={load} />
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
/** The hips are moved over the feet, wherever those have walked to. */
const overFeet = (axis: 0 | 1) => {
  const { read, write } = triple('hips', axis * 2)
  return { read: (pose: CharacterPose) => read(pose) - betweenFeet(pose)[axis], write: (pose: CharacterPose, value: number) => write(pose, Number((value + betweenFeet(pose)[axis]).toFixed(4))) }
}
const curl = (field: 'leftArm' | 'rightArm') => ({ read: (pose: CharacterPose) => pose[field]?.curl ?? 0, write: (pose: CharacterPose, value: number): CharacterPose => ({ ...pose, [field]: { ...pose[field], curl: value } }) })
const leg = (field: 'leftLeg' | 'rightLeg', of: 'pitch' | 'kneeOut') => ({ read: (pose: CharacterPose) => pose[field]?.[of] ?? 0, write: (pose: CharacterPose, value: number): CharacterPose => ({ ...pose, [field]: { ...pose[field], [of]: value } }) })
const DIALS: { group: string; dials: Dial[] }[] = [
  { group: 'Hips', dials: [
    { label: 'Height', min: -0.7, max: 0.3, step: 0.01, ends: ['lower', 'higher'], ...triple('hips', 1) }, { label: 'Forward', min: -0.6, max: 0.6, step: 0.01, ends: ['back', 'forward'], ...overFeet(1) }, { label: 'Side', min: -0.6, max: 0.6, step: 0.01, ends: ['their right', 'their left'], ...overFeet(0) },
    { label: 'Lean', min: -45, max: 90, step: 1, ends: ['back', 'forward'], ...triple('hipsTurn', 0) }, { label: 'Turn', min: -180, max: 180, step: 1, ends: ['right', 'left'], ...triple('hipsTurn', 1) }, { label: 'Tilt', min: -40, max: 40, step: 1, ends: ['right', 'left'], ...triple('hipsTurn', 2) }] },
  { group: 'Back', dials: [{ label: 'Lean', min: -40, max: 80, step: 1, ends: ['back', 'forward'], ...triple('spine', 0) }, { label: 'Turn', min: -80, max: 80, step: 1, ends: ['right', 'left'], ...triple('spine', 1) }, { label: 'Tilt', min: -45, max: 45, step: 1, ends: ['right', 'left'], ...triple('spine', 2) }] },
  { group: 'Head', dials: [{ label: 'Nod', min: -50, max: 50, step: 1, ends: ['up', 'down'], ...triple('head', 0) }, { label: 'Turn', min: -80, max: 80, step: 1, ends: ['right', 'left'], ...triple('head', 1) }, { label: 'Tilt', min: -40, max: 40, step: 1, ends: ['right', 'left'], ...triple('head', 2) }] },
  { group: 'Hands and feet', dials: [{ label: 'Left fist', min: 0, max: 1, step: 0.05, ends: ['open', 'closed'], ...curl('leftArm') }, { label: 'Right fist', min: 0, max: 1, step: 0.05, ends: ['open', 'closed'], ...curl('rightArm') },
    { label: 'Left foot', min: -60, max: 40, step: 1, ends: ['on its toes', 'on its heel'], ...leg('leftLeg', 'pitch') }, { label: 'Right foot', min: -60, max: 40, step: 1, ends: ['on its toes', 'on its heel'], ...leg('rightLeg', 'pitch') },
    { label: 'Left knee', min: -30, max: 70, step: 1, ends: ['in', 'out'], ...leg('leftLeg', 'kneeOut') }, { label: 'Right knee', min: -30, max: 70, step: 1, ends: ['in', 'out'], ...leg('rightLeg', 'kneeOut') }] },
]

function Body({ pose, still, onChange }: { pose: CharacterPose; still: boolean; onChange: (change: (pose: CharacterPose) => CharacterPose) => void }) {
  return <fieldset className="animate-body" disabled={!still}>{DIALS.map(({ group, dials }, index) => <details key={group} open={index === 0}><summary>{group}</summary>{dials.map(dial => {
    const value = dial.read(pose)
    return <label key={dial.label}><span>{dial.label}</span><input type="range" min={dial.min} max={dial.max} step={dial.step} value={Math.min(dial.max, Math.max(dial.min, value))} aria-label={`${group}: ${dial.label}, ${dial.ends[0]} to ${dial.ends[1]}`} title={`${dial.ends[0]} to ${dial.ends[1]}`}
      onChange={event => { const value = Number(event.target.value); onChange(now => dial.write(now, value)) }} /><output>{Number(value.toFixed(2))}</output></label>
  })}</details>)}</fieldset>
}

type Rigging = ReturnType<typeof useRigJob>
/** Follows a rig being made until it is known how it ended, whether or not this page started it. */
function useRigJob(started: string | null | undefined, onRigged: (assetId: string) => Promise<void>) {
  const [jobId, setJobId] = useState(started ?? undefined)
  const [job, setJob] = useState<JobSummary>()
  const [error, setError] = useState<string>()
  const done = useRef(onRigged)
  done.current = onRigged
  useEffect(() => { if (started) setJobId(current => current ?? started) }, [started])
  useEffect(() => {
    if (!jobId) return
    let live = true
    let timer = 0
    // Asked again until it is known how it ended; one lost answer is only one lost answer.
    const follow = async () => {
      try {
        const seen = await studioApi.job(jobId)
        if (!live) return
        setJob(seen)
        if (seen.state === 'Completed') {
          const made = await studioApi.preparationEvidence(jobId)
          if (!live) return
          if (made.derivativeAssetId) await done.current(made.derivativeAssetId)
          else setError('The rig finished, but no rigged model came back. Try again.')
          setJobId(undefined)
          return
        }
        if (seen.state !== 'Queued' && seen.state !== 'Running') { setJobId(undefined); return }
      } catch { /* Asked again below. */ }
      if (live) timer = window.setTimeout(() => void follow(), 1500)
    }
    void follow()
    return () => { live = false; window.clearTimeout(timer) }
  }, [jobId])
  const running = Boolean(jobId)
  const start = async (ask: () => Promise<JobSummary>) => {
    setError(undefined)
    try {
      const queued = await ask()
      setJob(queued)
      setJobId(queued.id)
      return true
    } catch (reason) { setError(words(reason, 'That rig could not be started.')); return false }
  }
  const status = <>
    {running && job && <p className="animate-quiet" role="status">{job.phase}</p>}
    {job && !running && job.state !== 'Completed' && <p className="animate-error" role="alert"><CircleAlert size={15} />{job.error ?? 'The rig was stopped before it was finished.'}</p>}
    {error && <p className="animate-error" role="alert"><CircleAlert size={15} />{error}</p>}
  </>
  return { running, start, status, said: running || Boolean(error) || Boolean(job && job.state !== 'Completed') }
}

function useRigTools() {
  const [readiness, setReadiness] = useState<ModelGenerationReadiness | null>()
  useEffect(() => { let live = true; studioApi.modelRigReadiness().then(answer => { if (live) setReadiness(answer) }).catch(() => { if (live) setReadiness(null) }); return () => { live = false } }, [])
  return readiness
}
const Unready = ({ readiness }: { readiness: ModelGenerationReadiness | null }) =>
  <p className="animate-error"><CircleAlert size={15} />{readiness?.detail ?? 'The rigging tools could not be reached.'} You can set them up in Settings.</p>

/** A model with no skeleton, and the way to give it one: the compiler's own humanoid route, started by the artist. */
function RigMaker({ character, rigging: { running, start, status }, onToast }: { character: CharacterDetail; rigging: Rigging; onToast: (message: string) => void }) {
  const readiness = useRigTools()
  const [busy, setBusy] = useState(false)
  const rig = async () => {
    setBusy(true)
    if (await start(() => studioApi.rigModel(character.assetId, `${character.name} (rigged)`))) onToast(`Rigging ${character.name}. It keeps going if you leave this page.`)
    setBusy(false)
  }
  return <section data-testid="rig-maker"><h3>Give it a skeleton</h3>
    <p>Framewright finds the joints of one standing, person-shaped character and builds a skeleton inside it. It suits an A or T pose with the arms clear of the body. The result is a new version for you to check; this one stays as it is.</p>
    {readiness === undefined ? <p className="animate-quiet">Checking the rigging tools…</p>
      : readiness?.canRun ? <button type="button" className="primary" data-testid="rig-start" disabled={busy || running} onClick={() => void rig()}>{running ? <LoaderCircle size={15} className="spin" /> : <Bone size={15} />}{running ? 'Rigging…' : 'Rig this character'}</button>
      : <Unready readiness={readiness} />}
    {status}
  </section>
}

/** The joint being put where it belongs, and the ones already moved. */
function JointFixer({ character, history, joint, both, centred, onJoint, onBoth, onCentred, onNear, onHistory }: {
  character: CharacterDetail; history: JointHistory; joint: string; both: boolean; centred: boolean; onJoint: (role: string) => void; onBoth: (on: boolean) => void; onCentred: (on: boolean) => void
  onNear: () => void; onHistory: (history: JointHistory) => void
}) {
  const joints = character.repair?.joints ?? []
  const chosen = joints.find(entry => entry.role === joint) ?? joints[0]
  const moved = joints.filter(entry => history.places[entry.role])
  const far = (role: string) => `${(movedBy(joints.find(entry => entry.role === role)!, history.places) * 100).toFixed(1)} cm`
  const name = (text: string) => text[0].toUpperCase() + text.slice(1)
  const twin = both ? otherSide(chosen.role) : undefined
  const back = [chosen.role, ...(twin ? [twin] : [])].filter(role => history.places[role])
  return <section data-testid="joint-fixer"><h3>Fix joints</h3>
    <p>Drag a joint to where it belongs: a knee inside the knee, a hip where the leg meets the body. Then look from the side and do the same.</p>
    <div className="animate-row animate-tools">
      <button type="button" className="icon-button" aria-label="Undo" title="Undo" disabled={history.past.length === 0} onClick={() => onHistory(undone(history))}><Undo2 size={16} /></button>
      <button type="button" className="icon-button" aria-label="Redo" title="Redo" disabled={history.future.length === 0} onClick={() => onHistory(redone(history))}><Redo2 size={16} /></button>
      <button type="button" className="compact" disabled={moved.length === 0} onClick={() => onHistory(changed(history, {}, true))}><RotateCcw size={15} />Put all back</button>
    </div>
    <label className="animate-check"><input type="checkbox" checked={both} data-testid="joint-both" onChange={event => onBoth(event.target.checked)} /> Move left and right together</label>
    <label className="animate-check"><input type="checkbox" checked={centred} onChange={event => onCentred(event.target.checked)} /> Keep it in the middle of the limb</label>
    <div className="animate-row"><label className="animate-grow">Joint<select value={chosen.role} data-testid="joint-choice" onChange={event => onJoint(event.target.value)}>{joints.map(entry => <option key={entry.role} value={entry.role}>{name(entry.words)}</option>)}</select></label>
      <button type="button" className="compact" onClick={onNear}><ZoomIn size={15} />Look closer</button></div>
    <p className="animate-keyline"><span role="status" data-testid="joint-moved">{history.places[chosen.role] ? `${name(chosen.words)}: ${far(chosen.role)} from where it was` : `${name(chosen.words)}: not moved`}</span>
      {history.places[chosen.role] && <button type="button" className="compact" onClick={() => onHistory(changed(history, without(history.places, ...back), true))}>{back.length > 1 ? 'Put both back' : 'Put back'}</button>}</p>
    {moved.length > 0 && <ul className="animate-chips" aria-label="Moved joints">{moved.map(entry => <li key={entry.role}><button type="button" className={entry.role === chosen.role ? 'active' : ''} onClick={() => onJoint(entry.role)}>{name(entry.words)} · {far(entry.role)}</button></li>)}</ul>}
    {both && !otherSide(chosen.role) && <p className="animate-quiet">There is only one of this joint, so nothing moves with it.</p>}
  </section>
}

const jointsMoved = (places: Places) => Object.keys(places).length === 1 ? 'You moved 1 joint.' : `You moved ${Object.keys(places).length} joints.`

/** How a version the compiler made is signed, with the compiler's own version after it when that is known. */
const COMPILER = 'Reference Asset Compiler'
/**
 * What the artist should hear about this character's rigs: joints placed on
 * this version that no rig was made from yet, and a newer rig nobody has
 * decided about. Both are asked of what is saved, so leaving and coming back
 * loses neither. A rig that failed or was stopped does not count as made.
 */
function useRigNews(assetId: string, versions: CharacterListItem[], placing: Places | undefined, running: boolean): { unrigged?: Places; ready?: CharacterListItem } {
  const moved = useMemo(() => placing ?? readJoints(assetId), [assetId, placing])
  const here = versions.find(version => version.assetId === assetId)
  const newest = versions.filter(version => version.hasSkeleton).reduce<CharacterListItem | undefined>((last, next) => !last || next.revisionNumber > last.revisionNumber ? next : last, undefined)
  const newer = here && newest && newest.revisionNumber > here.revisionNumber ? newest.assetId : undefined
  // Nothing is said until it is known.
  const [known, setKnown] = useState<{ rigged?: Places; undecided: boolean }>()
  useEffect(() => {
    setKnown(undefined)
    if (running) return
    let live = true
    const [asked, before] = [readAsked(assetId), readJoints(assetId)]
    void Promise.all([
      asked ? studioApi.job(asked.jobId).then(job => job.state === 'Completed').catch(() => false) : false,
      newer || (before && !asked) ? studioApi.assetRevisions(assetId).catch(() => []) : [],
    ]).then(([finished, saved]) => {
      if (!live) return
      // Rigs from before the asking was written down still say which version their joints were placed on.
      const from = saved.find(version => version.id === assetId)?.revisionNumber
      const older = !asked && saved.some(version => version.revisionPrompt.includes(`Made after version ${from}, with joints placed by hand`))
      const last = saved.find(version => version.id === newer)
      setKnown({ rigged: finished ? asked?.places : older ? before : undefined,
        undecided: Boolean(last && !last.isCurrentRevision && last.revisionEngine.startsWith(COMPILER) && !last.preparationAcceptedAt && !last.preparationAcceptanceNote) })
    })
    return () => { live = false }
  }, [assetId, newer, running])
  if (running || !known) return {}
  return { unrigged: moved && Object.keys(moved).length > 0 && !(known.rigged && samePlaces(known.rigged, moved)) ? moved : undefined, ready: known.undecided ? newest : undefined }
}

function useRepair(character: CharacterDetail | undefined, { start }: Rigging, onToast: (message: string) => void) {
  const readiness = useRigTools()
  const [busy, setBusy] = useState(false)
  const rig = async (joints?: Places) => {
    if (!character) return
    setBusy(true)
    const ask = async () => {
      const queued = await studioApi.repairCharacter(character.assetId, joints)
      if (joints) keepAsked(character.assetId, { jobId: queued.id, places: joints })
      return queued
    }
    if (await start(ask)) onToast(`Making a new rig for ${character.name}. It keeps going if you leave this page.`)
    setBusy(false)
  }
  return { readiness, busy, rig }
}

/** The ways to put a rig right. Each makes a new version; the one being looked at is never changed. */
function RigRepair({ repair, places, unrigged, ready, running, making: { readiness, busy, rig }, onFix, onClose, onVersion }: { repair: CharacterRepair; places?: Places; unrigged: boolean; ready?: CharacterListItem; running: boolean; making: ReturnType<typeof useRepair>; onFix: () => void; onClose: () => void; onVersion: (id: string) => void }) {
  const count = Object.keys(places ?? {}).length
  // These joints have their rig, so what is next is to look at it.
  const made = count > 0 && !unrigged ? ready : undefined
  const kept = <p className="animate-quiet">It takes a few minutes and becomes a new version for you to check. This version stays, and so do the motions saved for it: they fit this skeleton, not the new one.</p>
  return <section data-testid="rig-repair">{!places && <h3>Fix the rig</h3>}
    {repair.problem ? <p>{repair.problem}</p> : readiness === undefined ? <p className="animate-quiet">Checking the rigging tools…</p> : !readiness?.canRun ? <Unready readiness={readiness} /> : <>
      {places ? <>
        {unrigged && <p data-testid="joints-unrigged">{jointsMoved(places)} Nothing changes in how this character moves until you make a rig with them.</p>}
        {made ? <button type="button" className="primary" data-testid="joints-open" onClick={() => onVersion(made.assetId)}>Open version {made.revisionNumber}</button>
          : readiness.rigTakesJoints ? <button type="button" className="primary" data-testid="joints-rig" disabled={busy || running || count === 0} onClick={() => void rig(places)}>{running ? <LoaderCircle size={15} className="spin" /> : <Bone size={15} />}{running ? 'Rigging…' : 'Make a rig with these joints'}</button>
          : <p className="animate-error"><CircleAlert size={15} />The rigging tools on this computer are older than placing joints by hand. Update the Reference Asset Compiler to use them. Your joints are kept.</p>}
      </> : <div className="animate-row">
        {repair.joints.length > 0 && <button type="button" className="primary" data-testid="joints-fix" onClick={onFix}><Crosshair size={15} />Fix joints by hand</button>}
        <button type="button" className="secondary" data-testid="rig-again" disabled={busy || running} onClick={() => void rig()}>{running ? <LoaderCircle size={15} className="spin" /> : <RotateCcw size={15} />}{running ? 'Rigging…' : 'Find every joint again'}</button></div>}
      {!made && kept}</>}
    {places && <button type="button" className="secondary" data-testid="joints-close" onClick={onClose}>{unrigged ? 'Close without making a rig' : 'Close'}</button>}
  </section>
}

/** What was on screen when the artist began to write. */
type Seen = { source?: CharacterMotionSource; time?: number; viewYaw: number; viewPitch: number }
const seenAs = (character: CharacterDetail, source?: CharacterMotionSource | null, time?: number | null) => {
  if (!source) return undefined
  const name = source.motion ? character.motions.find(entry => entry.id === source.motion)?.name ?? source.motion : source.clip ?? (source.script ? source.script.name || 'A motion being made' : 'At rest')
  return time ? `${name}, ${seconds(time)}` : name
}

function NoteWriter({ seen, character, onClose, onSaved }: { seen: Seen; character: CharacterDetail; onClose: () => void; onSaved: () => Promise<void> }) {
  const [body, setBody] = useState('')
  const [part, setPart] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string>()
  const save = async () => {
    setBusy(true); setError(undefined)
    try { await studioApi.addCharacterNote(character.assetId, { ...seen, body: body.trim(), part: part || undefined }); await onSaved() }
    catch (reason) { setError(words(reason, 'That could not be kept.')); setBusy(false) }
  }
  const at = seenAs(character, seen.source, seen.time)
  return <section className="animate-decision" data-testid="note-writer"><h3>What's wrong?</h3>
    <textarea autoFocus rows={3} maxLength={2000} value={body} aria-label="What's wrong?" placeholder="The knee bends too low…" data-testid="note-body" onChange={event => setBody(event.target.value)} />
    {(character.repair?.joints.length ?? 0) > 0 && <label>Where?<select value={part} data-testid="note-part" onChange={event => setPart(event.target.value)}><option value="">All of it</option>{character.repair!.joints.map(entry => <option key={entry.role} value={entry.role}>{entry.words[0].toUpperCase() + entry.words.slice(1)}</option>)}</select></label>}
    <p className="animate-quiet">Kept with it: {at ? `${at}, ` : ''}seen from where you are looking now.</p>
    <div className="animate-row"><button type="button" className="primary" data-testid="note-save" disabled={busy || !body.trim()} onClick={() => void save()}><Check size={15} />Keep this note</button><button type="button" className="secondary" onClick={onClose}>Cancel</button></div>
    {error && <p className="animate-error" role="alert"><CircleAlert size={15} />{error}</p>}
  </section>
}

/** What has been said about this character. An assistant reads the same list, and its suggestions arrive in it. */
function Notes({ notes, assetId, character, onShow, onDone }: { notes: CharacterNote[]; assetId: string; character: CharacterDetail; onShow: (note: CharacterNote) => void; onDone: () => Promise<unknown> }) {
  const [all, setAll] = useState(false)
  const [error, setError] = useState<string>()
  const open = notes.filter(note => note.state === 'Open')
  const closed = notes.length - open.length
  if (notes.length === 0) return null
  const finish = async (note: CharacterNote) => {
    setError(undefined)
    try { await studioApi.resolveAssetReviewNote(note.id); await onDone() } catch (reason) { setError(words(reason, 'That note could not be closed.')) }
  }
  return <section data-testid="character-notes"><h3>Notes{open.length > 0 && <small> · {open.length} open</small>}</h3>
    {open.length === 0 && <p className="animate-quiet">Everything said about this character is dealt with.</p>}
    <ul className="animate-notes">{(all ? notes : open).map(note => {
      const part = character.repair?.joints.find(entry => entry.role === note.context.part)?.words
      const joints = note.context.joints ? Object.keys(note.context.joints).length : 0
      const about = [note.context.byAssistant ? 'From the assistant' : undefined, note.assetId === assetId ? undefined : `Version ${note.revisionNumber}`, part, seenAs(character, note.context.source, note.context.time)].filter(Boolean)
      return <li key={note.id} data-testid="character-note" className={note.state === 'Open' ? '' : 'done'}><p>{note.body}</p>{about.length > 0 && <small>{about.join(' · ')}</small>}
        <div className="animate-row"><button type="button" className="compact" data-testid="note-show" onClick={() => onShow(note)}><Crosshair size={14} />{joints ? `Try ${joints === 1 ? 'this joint' : `these ${joints} joints`}` : 'Show me'}</button>
          {note.state === 'Open' && <button type="button" className="compact" data-testid="note-done" onClick={() => void finish(note)}><Check size={14} />Done</button>}</div></li>
    })}</ul>
    {closed > 0 && <button type="button" className="compact" onClick={() => setAll(value => !value)}>{all ? 'Hide the ones dealt with' : `Show ${closed} dealt with`}</button>}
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
