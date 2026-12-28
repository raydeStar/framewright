import { withKey, type MotionDraft } from './characterMotion.ts'
import type { CharacterMotionScript, CharacterPart, CharacterPose, CharacterPoseResult, Triple } from './types'

export interface Edit {
  id: number
  script: CharacterMotionScript
  /** The saved motion this will be a new version of. */
  replaces?: string
  saved: boolean
  /** Brought back from an earlier visit, or given a name: work that exists nowhere else, though no step can be undone. */
  touched: boolean
  past: CharacterMotionScript[]
  future: CharacterMotionScript[]
}
type Drag = { part: CharacterPart; to: Triple }
type Change = (pose: CharacterPose) => CharacterPose
/** One pose being worked on, and the moment and edit it belongs to, whatever is on screen by the time it is done. */
interface Pending { edit: number; at: number; pose: CharacterPose; timer?: ReturnType<typeof setTimeout> }
interface Step { pending: Pending; drag?: Drag; change?: Change }

export interface MotionEditsHost {
  /** Works a pose out, with one part dragged. */
  solve: (pose: CharacterPose, drag?: Drag) => Promise<CharacterPoseResult>
  /** What the pose is at a moment of a script. */
  read: (script: CharacterMotionScript, time: number) => Promise<CharacterPoseResult>
  changed: () => void
  failed: (reason: unknown) => void
  keep: (draft: MotionDraft | undefined) => void
  /** How long a hand rests before its pose becomes a key. */
  rest?: number
}

/**
 * A motion being changed.
 *
 * Drags and sliders arrive faster than the service answers, and the artist may
 * scrub, save, undo or leave before it does. Everything asked for waits in one
 * line, in order, tied to the moment it was made at. So a change always lands on
 * its own key, a save holds every change made before it, and nothing answered
 * late can land on something else.
 */
export class MotionEdits {
  edit?: Edit
  time = 0
  pose: CharacterPose = {}
  posed?: CharacterPoseResult
  private readonly host: MotionEditsHost
  private ids = 0
  /** The script and moment `pose` was read from; without it nothing is changed from that pose. */
  private known?: { script: CharacterMotionScript; time: number }
  private pending?: Pending
  private line: Step[] = []
  private running?: Promise<void>
  private commits: Promise<void> = Promise.resolve()

  constructor(host: MotionEditsHost) { this.host = host }

  open(script: CharacterMotionScript, more: { replaces?: string; saved?: boolean; restored?: boolean } = {}) {
    this.drop()
    this.edit = { id: ++this.ids, script, replaces: more.replaces, saved: more.saved ?? false, touched: more.restored ?? false, past: [], future: [] }
    this.time = 0
    this.known = undefined
    this.posed = undefined
    this.keep()
    this.host.changed()
    this.refresh()
  }

  /** Lets the motion go, with whatever was not saved. */
  discard() {
    this.drop()
    this.edit = undefined
    this.posed = undefined
    this.host.keep(undefined)
    this.host.changed()
  }

  /** Whether letting go of this now would lose work. */
  get unsaved() { return Boolean(this.edit && !this.edit.saved && (this.edit.touched || this.edit.past.length > 0 || this.pending)) }

  moveTo(time: number) {
    if (time === this.time) return
    void this.settle()
    this.time = time
    // Until the answer comes, the motion's own frame is shown and not the pose of the moment left behind.
    this.posed = undefined
    this.host.changed()
    this.refresh()
  }

  rename(name: string) {
    if (!this.edit) return
    const script = { ...this.edit.script, name }
    if (this.known?.script === this.edit.script) this.known = { ...this.known, script }
    this.edit = { ...this.edit, script, saved: false, touched: true }
    this.keep()
    this.host.changed()
  }

  drag(part: CharacterPart, to: Triple) { this.alter({ drag: { part, to } }) }
  turn(change: Change) { this.alter({ change }) }

  /** A change to the script as a whole, after everything already asked for is in it. */
  async reshape(change: (script: CharacterMotionScript) => CharacterMotionScript) {
    await this.settle()
    if (this.edit) this.put(change(this.edit.script))
  }

  undo() { return this.step('past', 'future') }
  redo() { return this.step('future', 'past') }

  /** Saves what is on screen. An answer that comes back after this motion was closed changes nothing. */
  async save(send: (script: CharacterMotionScript, replaces?: string) => Promise<{ id: string }>, asAnother: boolean): Promise<boolean> {
    await this.settle()
    const sent = this.edit
    if (!sent) return false
    const kept = await send(sent.script, asAnother ? undefined : sent.replaces)
    if (this.edit?.id !== sent.id) return true
    this.edit = { ...this.edit, replaces: kept.id, saved: this.edit.script === sent.script }
    this.keep()
    this.host.changed()
    return true
  }

  /** Finishes what is still being worked out and makes it a key. */
  settle(): Promise<void> {
    const pending = this.pending
    if (pending) {
      clearTimeout(pending.timer)
      this.pending = undefined
      this.commits = this.commits.then(async () => {
        while (this.running) await this.running
        if (this.edit?.id === pending.edit) this.put(withKey(this.edit.script, pending.at, pending.pose), pending.at)
      })
    }
    return this.commits
  }

  private alter(what: { drag?: Drag; change?: Change }) {
    if (!this.edit || this.known?.script !== this.edit.script || this.known.time !== this.time) return
    this.pending ??= { edit: this.edit.id, at: this.time, pose: this.pose }
    clearTimeout(this.pending.timer)
    const last = this.line.at(-1)
    // A finger moving on replaces where it was a moment ago; everything else is done in turn.
    if (last && last.pending === this.pending && last.drag && last.drag.part === what.drag?.part) last.drag = what.drag
    else if (last && last.pending === this.pending && last.change && what.change) { const [first, then] = [last.change, what.change]; last.change = pose => then(first(pose)) }
    else this.line.push({ pending: this.pending, ...what })
    if (what.change) { this.pose = what.change(this.pose); this.host.changed() }
    this.running ??= this.run()
  }

  private async run() {
    // Lets a burst that arrives together be one question.
    await Promise.resolve()
    for (let next = this.line.shift(); next; next = this.line.shift()) {
      const { pending, drag, change } = next
      const before = pending.pose
      if (change) pending.pose = change(pending.pose)
      try {
        const answer = await this.host.solve(pending.pose, drag)
        if (drag) pending.pose = answer.pose
        if (this.pending === pending) this.posed = answer
      } catch (reason) {
        pending.pose = before
        this.host.failed(reason)
      }
      if (this.pending === pending) {
        this.pose = this.line.reduce((pose, step) => step.pending === pending && step.change ? step.change(pose) : pose, pending.pose)
        this.host.changed()
      }
    }
    this.running = undefined
    if (this.pending) this.pending.timer = setTimeout(() => void this.settle(), this.host.rest ?? 250)
  }

  private put(script: CharacterMotionScript, at?: number) {
    if (!this.edit || script === this.edit.script) return
    // A pose just made into the key at this moment is known already; asking again would only pause the hand.
    const here = at !== undefined && at === this.time && this.known?.time === at
    this.edit = { ...this.edit, script, saved: false, past: [...this.edit.past.slice(-49), this.edit.script], future: [] }
    this.after(here)
  }

  private async step(from: 'past' | 'future', to: 'past' | 'future') {
    await this.settle()
    const script = this.edit?.[from].at(-1)
    if (!this.edit || !script) return
    this.edit = {
      ...this.edit, saved: false, [from]: this.edit[from].slice(0, -1), [to]: [...this.edit[to], this.edit.script],
      // A name is not a step of the motion, so stepping back through poses leaves it alone.
      script: { ...script, name: this.edit.script.name },
    }
    this.after(false)
  }

  private after(known: boolean) {
    const script = this.edit!.script
    this.time = Math.min(this.time, script.duration)
    this.known = known ? { script, time: this.time } : undefined
    if (!known) this.posed = undefined
    this.keep()
    this.host.changed()
    if (!known) this.refresh()
  }

  private refresh() {
    const [edit, time] = [this.edit, this.time]
    if (!edit) return
    void this.host.read(edit.script, time).then(answer => {
      if (this.edit?.script !== edit.script || this.time !== time || this.pending) return
      this.known = { script: edit.script, time }
      this.pose = answer.pose
      this.posed = answer
      this.host.changed()
    }).catch(this.host.failed)
  }

  private keep() { if (this.edit) this.host.keep(this.edit.saved ? undefined : { script: this.edit.script, replaces: this.edit.replaces }) }
  private drop() { clearTimeout(this.pending?.timer); this.pending = undefined; this.line = [] }
}
