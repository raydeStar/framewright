import { useEffect, useRef, useState } from 'react'
import { Pause, Play } from 'lucide-react'
import type { MusicRenderSummary } from '../types'

type Deck = {
  context: AudioContext
  channels: { sound: AudioBufferSourceNode; level: GainNode }[]
  start: number
  length: number
  cache: Map<string, AudioBuffer>
  ticket: number
  abort: AbortController
}

function silence(deck: Deck) {
  deck.ticket++
  for (const c of deck.channels) {
    c.sound.stop()
    c.sound.disconnect()
    c.level.disconnect()
  }
  deck.channels = []
}

function cue(deck: Deck, side: number, gains: number[]) {
  const now = deck.context.currentTime
  deck.channels.forEach(({level}, i) => {
    level.gain.cancelScheduledValues(now)
    level.gain.setValueAtTime(level.gain.value, now)
    level.gain.linearRampToValueAtTime(i === side ? gains[i] : 0, now + .014)
  })
}

const clock = (n: number) => Math.floor(n / 60) + ':' + String(Math.floor(n % 60)).padStart(2, '0')

/** All buffer sources share the same render quantum. Switching only touches the faders. */
export default function ScoreAudition({ pair, gains, side, duration }: {
  pair: Pick<MusicRenderSummary, 'id'|'assetUrl'>[]; gains: number[]; side: number; duration: number
}) {
  const owner = useRef<Deck | undefined>(undefined)
  const [state, setState] = useState<'idle'|'loading'|'playing'>('idle')
  const [position, setPosition] = useState(0)
  const [failed, setFailed] = useState(false)
  const first = gains[0]
  const second = gains[1]
  const third = gains[2]
  useEffect(() => {
    if (owner.current) cue(owner.current, side, [first, second, third])
  }, [side, first, second, third])
  useEffect(() => () => {
    const deck = owner.current
    if (deck) {
      deck.abort.abort()
      silence(deck)
      void deck.context.close()
      owner.current = undefined
    }
  }, [])
  useEffect(() => {
    if (state !== 'playing') return
    const refresh = window.setInterval(() => {
      const d = owner.current
      if (!d) return
      const cursor = Math.max(0, d.context.currentTime - d.start)
      if (cursor >= d.length) { silence(d); setPosition(0); setState('idle') }
      else setPosition(cursor)
    }, 50)
    return () => window.clearInterval(refresh)
  }, [state])

  const run = (d: Deck, at: number, selected: number) => {
    silence(d)
    const when = d.context.currentTime + .035
    d.start = when - at
    d.length = Math.min(duration, ...pair.map(item => d.cache.get(item.id)!.duration))
    d.channels = pair.map((item, index) => {
      const sound = d.context.createBufferSource()
      const level = d.context.createGain()
      sound.buffer = d.cache.get(item.id)!
      level.gain.value = index === selected ? gains[index] : 0
      sound.connect(level).connect(d.context.destination)
      return { sound, level }
    })
    for (const {sound} of d.channels) sound.start(when, at)
    setState('playing')
  }
  const lastSide = useRef(side)
  useEffect(() => { lastSide.current = side }, [side])

  const listen = async () => {
    if (state !== 'idle') {
      if (owner.current) {
        const d = owner.current
        if (state === 'playing') setPosition(Math.max(0, d.context.currentTime - d.start))
        silence(d)
      }
      setState('idle')
      return
    }
    setState('loading')
    try {
      const d = owner.current ??= { context: new AudioContext(), channels: [], start: 0, length: 0,
        cache: new Map<string, AudioBuffer>(), ticket: 0, abort: new AbortController() }
      const ticket = ++d.ticket
      await d.context.resume()
      await Promise.all(pair.map(async item => {
        if (d.cache.has(item.id)) return
        const response = await fetch(item.assetUrl, {signal: d.abort.signal})
        if (!response.ok) throw Error()
        const buffer = await d.context.decodeAudioData(await response.arrayBuffer())
        if (d.ticket === ticket) d.cache.set(item.id, buffer)
      }))
      if (ticket === d.ticket) run(d, position >= duration-.04 ? 0 : position, lastSide.current)
    } catch {
      if (owner.current) silence(owner.current)
      setState('idle'); setFailed(true)
    }
  }
  if (failed) return <div><p role="alert">This browser could not decode the recordings on a shared clock. Use raw playback below. Loudness matching is unavailable.</p>
    <audio controls preload="metadata" src={pair[side].assetUrl} /></div>
  return <div className="score-row">
    <button className="primary" onClick={() => void listen()}>{state === 'idle' ? <Play size={15}/> : <Pause size={15}/>}{state === 'playing' ? 'Pause' : state === 'loading' ? 'Cancel loading' : 'Play'}</button>
    <input aria-label="Listening position" type="range" min={0} max={duration} step={0.01} value={position} disabled={state === 'loading'} onChange={e => {
      const at = Number(e.target.value)
      setPosition(at)
      if (owner.current && state === 'playing') run(owner.current, at, side)
    }}/>
    <span>{clock(position)} / {clock(duration)}</span>
  </div>
}
