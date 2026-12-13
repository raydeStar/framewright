import type { MusicCompositionRevisionSummary, MusicCompositionSummary } from './types.ts'

export interface Cue { at: number; text: string }
export interface Chapter extends Cue { section: number }
export interface Pitch { name: string; midi: number; start: number; length: number }
export interface Bar { chord: string; notes: Pitch[] }
export interface Passage extends Cue { index: number; bars: Bar[]; note: string; end: number; first: number; lyrics: string[] }
export interface SongBook { description: string; words: Cue[]; chapters: Chapter[]; moments: Cue[] }

// A rendering belongs to the revision that produced it, even after another edit.
export function scoreFor(songs: MusicCompositionSummary[], assetId: string) {
  for (const song of songs) {
    const revision = song.revisions.find(r => r.renders.some(t => t.assetId === assetId))
    if (revision) return revision
  }
}

export function clock(seconds: number) {
  const n = Number.isFinite(seconds) && seconds > 0 ? Math.floor(seconds) : 0
  return Math.floor(n / 60) + ':' + String(n % 60).padStart(2, '0')
}

export function stamp(seconds: number) {
  const n = Math.max(0, Math.round(seconds * 100))
  return '[' + clock(Math.floor(n / 100)).padStart(5, '0') + '.' + String(n % 100).padStart(2, '0') + ']'
}

// LRC titles are an optional display label. Keep filenames and revision
// identifiers available to the inspector and to pipeline integrations.
export function trackTitle(notes: string) {
  return /^\[ti:([^\]\r\n]+)\][ \t]*$/im.exec(notes)?.[1].trim() || undefined
}

// The artist can paste ordinary timed lyrics in Notes. A star bookmarks a
// listening cue, and a numbered chapter pins a bar group to this performance.
export function readBook(notes: string, duration: number): SongBook {
  const words: Cue[] = [], chapters: Chapter[] = [], moments: Cue[] = [], prose: string[] = []
  for (const line of notes.split(/\r?\n/)) {
    if (trackTitle(line)) continue
    const times = line.match(/^(?:\[\d{1,4}:[0-5]\d(?:[.:]\d{1,3})?\])+/)
    if (!times) { if (line.trim()) prose.push(line.trim()); continue }
    const text = line.slice(times[0].length).trim()
    const section = text.match(/^#(\d+)\s+(.+)$/)
    for (const [, min, sec, fraction] of times[0].matchAll(/\[(\d+):(\d+)(?:[.:](\d+))?\]/g)) {
      const at = Number(min) * 60 + Number(sec) + Number('0.' + (fraction ?? '0'))
      if (section && at <= duration + .005) {
        // A chapter pinned to the very end belongs to the score only.
        chapters.push({ at: at >= duration - .005 ? duration : at, section: Number(section[1]) - 1, text: section[2] })
      } else if (at >= duration || section) continue
      else if (text.startsWith('★')) moments.push({ at, text: text.slice(1).trim() })
      else words.push({ at, text })
    }
  }
  const byTime = (a: Cue, b: Cue) => a.at - b.at
  return { description: prose.join('\n'), words: words.sort(byTime), chapters: chapters.sort(byTime), moments: moments.sort(byTime) }
}

const naturals: Record<string, number> = { C: 0, D: 2, E: 4, F: 5, G: 7, A: 9, B: 11 }
const accidentals: Record<string, number> = { '^': 1, _: -1, '=': 0 }
function signature(key: string) {
  const fifths = ['Cb','Gb','Db','Ab','Eb','Bb','F','C','G','D','A','E','B','F#','C#']
  const minor = ['Abm','Ebm','Bbm','Fm','Cm','Gm','Dm','Am','Em','Bm','F#m','C#m','G#m','D#m','A#m']
  const index = key.endsWith('m') ? minor.indexOf(key) : fifths.indexOf(key)
  if (index < 0) return
  const n = index - 7
  return Object.fromEntries([...(n < 0 ? 'BEADGCF' : 'FCGDAEB').slice(0, Math.abs(n))].map(name => [name, Math.sign(n)]))
}

function parseBar(line: string, units: number, key: Record<string, number>): Pitch[] | undefined {
  const body = line.replace(/"[^"]*"/g, '').replace(/\s/g, '')
  const overrides = new Map<string, number>()
  const notes: Pitch[] = []
  let cursor = 0, ticks = 0
  for (const token of body.matchAll(/([_^=]?)([A-Ga-gz])([,']*)(\d*)/g)) {
    if (token.index !== cursor) return
    const [, alter, letter, octave, len] = token
    cursor += token[0].length
    const amount = Number(len || 1)
    if (!amount || ticks + amount > units) return
    if (letter !== 'z') {
      const degree = letter.toUpperCase()
      const register = (degree === letter ? 4 : 5) + [...octave].reduce((sum, c) => sum + (c === ',' ? -1 : 1), 0)
      if (alter) overrides.set(degree + register, accidentals[alter])
      const shift = overrides.get(degree + register) ?? key[degree] ?? 0
      const midi = (register + 1) * 12 + naturals[degree] + shift
      if (midi < 0 || midi > 127) return
      notes.push({ name: degree + (shift === -1 ? '♭' : shift === 1 ? '♯' : '') + register, midi, start: ticks / units, length: amount / units })
    }
    ticks += amount
  }
  return cursor === body.length && ticks === units ? notes : undefined
}

// Only display notation we actually understand. If a voice uses a different
// dialect, keep the section text and original ABC download intact.
export function readBars(abc: string, total: number): (Pitch[] | undefined)[] {
  const body = (abc ?? '').replace(/\r/g, '')
  const key = signature(/^K:\s*([A-G][b#]?m?)\s*$/m.exec(body)?.[1] ?? '')
  const meter = /^M:\s*(\d+)\/(\d+)\s*$/m.exec(body)
  const unit = /^L:\s*1\/(\d+)\s*$/m.exec(body)
  if (!key || !meter || !unit || total < 1 || total > 4096) return []
  const units = Number(unit[1]) * Number(meter[1]) / Number(meter[2])
  if (!Number.isInteger(units) || units < 1 || units > 512) return []
  const voices = { Vocal: [] as string[], Ins: [] as string[] }
  let part: keyof typeof voices | undefined
  for (const line of body.split('\n').map(t => t.trim())) {
    if (line.startsWith('V:')) {
      const name = /^V:\s*(\w+)/.exec(line)?.[1]
      part = name === 'Vocal' || name === 'Ins' ? name : undefined
    } else if (part && line && !/^(?:%|[A-Za-z]:)/.test(line)) {
      voices[part].push(...line.split('|').filter(b => b.trim()))
    }
  }
  if ([voices.Ins, voices.Vocal].some(v => v.length && v.length !== total)) return []
  return Array.from({ length: total }, (_, i) => {
    const voice = voices.Vocal.length ? parseBar(voices.Vocal[i], units, key) : []
    if (!voice || voice.length) return voice
    return voices.Ins.length ? parseBar(voices.Ins[i], units, key) : undefined
  })
}

export function musicGuide(revision: MusicCompositionRevisionSummary | undefined, book: SongBook, duration: number) {
  const sections = revision?.composition.sections ?? []
  const total = sections.reduce((s, entry) => s + entry.bars, 0)
  if (!duration || !Number.isFinite(duration) || !total || total > 4096 || sections.some(s => !Number.isInteger(s.bars) || s.bars < 1))
    return { passages: [] as Passage[], lines: book.words, estimated: false }
  const pitches = readBars(revision?.abcNotation ?? '', total)
  // Interpolate untimed sections by their bar counts. A single chapter
  // marker should never make the rest of the song disappear.
  const offsets = [0]
  for (const section of sections) offsets.push(offsets[offsets.length - 1] + section.bars)
  const anchors = new Map([[0, 0], [sections.length, duration]])
  if (book.chapters.every((c, i, arr) => c.section >= 0 && c.section < sections.length &&
    (!i || (c.section > arr[i - 1].section && c.at > arr[i - 1].at)))) {
    for (const c of book.chapters) anchors.set(c.section, c.at)
  }
  const times: number[] = []
  let left = 0
  for (let right = 1; right <= sections.length; right++) {
    if (!anchors.has(right)) continue
    const start = anchors.get(left)!, span = anchors.get(right)! - start
    for (let j = left; j < right; j++)
      times.push(start + span * (offsets[j] - offsets[left]) / (offsets[right] - offsets[left]))
    left = right
  }
  times.push(duration)
  const passages = sections.map((section, index) => {
    const first = offsets[index], at = times[index], end = times[index + 1]
    const bars = Array.from({ length: section.bars }, (_, offset) => ({ chord: section.chords[offset] ?? '', notes: pitches[first + offset] ?? [] }))
    const lyrics = section.lyrics.split(/\r?\n/).map(t => t.trim()).filter(Boolean)
    const passage = { at, end, index, bars, note: section.melody, text: section.type, first, lyrics }
    return passage
  })
  const estimated = !book.words.length && passages.some(p => p.lyrics.length)
  const lines = estimated ? passages.filter(p => p.end > p.at).flatMap(p => p.lyrics.length
    ? p.lyrics.map((text, i) => ({ text, at: p.at + i * (p.end - p.at) / p.lyrics.length }))
    : [{ at: p.at, text: '' }]) : book.words
  return { passages, lines, estimated }
}

export function nowPlaying(passages: Passage[], time: number) {
  const section = passages.find(s => time >= s.at && time < s.end)
  if (!section) return
  const position = (time - section.at) / (section.end - section.at) * section.bars.length
  const index = Math.min(section.bars.length - 1, Math.floor(position))
  const beat = position - index
  const bar = section.bars[index]
  const pitch = bar.notes.find(n => beat >= n.start && beat < n.start + n.length)
  return { section, bar, pitch, index, beat }
}
