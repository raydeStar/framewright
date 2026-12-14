import { useEffect, useRef, useState } from 'react'
import { Pause, Play, Repeat } from 'lucide-react'
import { cursor, eightBars } from '../listening'
import type { MusicRenderSummary } from '../types'

type Deck = {
  context: AudioContext
  channels: { sound: AudioBufferSourceNode; level: GainNode }[]
  start: number
  length: number
  cache: Map<string, AudioBuffer>
  loop?: [number,number]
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
export interface RoomControls {
  at: number
  buffers: AudioBuffer[]
  wave: Float32Array
  cues: {name:string;time:number}[]
  tempo: number
  meter: string
  select: (index:number)=>void
}

export default function ScoreAudition({ pair, gains, side, duration, room }: {
  room?: RoomControls
  pair: Pick<MusicRenderSummary, 'id'|'assetUrl'>[]; gains: number[]; side: number; duration: number
}) {
  const owner = useRef<Deck | undefined>(undefined)
  const [state, setState] = useState<'idle'|'loading'|'playing'>('idle')
  const [position, setPosition] = useState(room && room.at<duration ? room.at : 0)
  const [failed, setFailed] = useState(false)
  const [loopAt, setLoopAt] = useState<number>()
  const first = gains[0]
  const second = gains[1]
  const third = gains[2]
  const fourth = gains[3]
  useEffect(() => {
    if (owner.current) cue(owner.current, side, [first, second, third, fourth])
  }, [side, first, second, third, fourth])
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
      const at = cursor(d.context.currentTime - d.start,d.length,d.loop)
      if (at >= d.length) { silence(d); setPosition(0); setState('idle') }
      else setPosition(at)
    }, 50)
    return () => window.clearInterval(refresh)
  }, [state])

  const run = (d: Deck, at: number, selected: number, repeat: number | undefined) => {
    silence(d)
    const when = d.context.currentTime + .035
    d.start = when - at
    d.length = Math.min(duration, ...pair.map(item => d.cache.get(item.id)!.duration))
    d.loop = room && repeat !== undefined ? eightBars(repeat,d.length,room.tempo,room.meter) : undefined
    d.channels = pair.map((item, index) => {
      const sound = d.context.createBufferSource()
      const level = d.context.createGain()
      sound.buffer = d.cache.get(item.id)!
      if (d.loop) {
        sound.loop = true
        sound.loopStart = d.loop[0]
        sound.loopEnd = d.loop[1]
      }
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
        if (state === 'playing') setPosition(cursor(d.context.currentTime - d.start,d.length,d.loop))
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
      if (room) pair.forEach((item,i)=>d.cache.set(item.id,room.buffers[i]))
      await Promise.all(pair.map(async item => {
        if (d.cache.has(item.id)) return
        const response = await fetch(item.assetUrl, {signal: d.abort.signal})
        if (!response.ok) throw Error()
        const buffer = await d.context.decodeAudioData(await response.arrayBuffer())
        if (d.ticket === ticket) d.cache.set(item.id, buffer)
      }))
      if (ticket === d.ticket) run(d, position >= duration-.04 ? 0 : position, lastSide.current, loopAt)
    } catch {
      if (owner.current) silence(owner.current)
      setState('idle'); setFailed(true)
    }
  }
  const jump = (seconds:number, repeat = loopAt !== undefined) => {
    const at = repeat && room ? eightBars(seconds,duration,room.tempo,room.meter)[0] : seconds
    setPosition(at)
    setLoopAt(repeat ? at : undefined)
    if (owner.current && state==='playing') run(owner.current,at,side,repeat ? at : undefined)
  }
  const toggle = () => jump(position, loopAt === undefined)
  useEffect(() => {
    if (!room || failed) return
    const keys = (e: KeyboardEvent) => {
      if (e.altKey || e.ctrlKey || e.metaKey || e.repeat || (e.target as HTMLElement)?.closest('select,input,textarea,a,[contenteditable=true]')) return
      const index = 'ABCD'.indexOf(e.key.toUpperCase())
      if (index >= 0 && index < pair.length) room.select(index)
      if (e.code==='Space') { e.preventDefault(); void listen() }
      if (e.key.toLowerCase()==='l' && state!=='loading') toggle()
    }
    window.addEventListener('keydown',keys)
    return () => window.removeEventListener('keydown',keys)
  })
  const region=room && loopAt !== undefined ? eightBars(loopAt,duration,room.tempo,room.meter) : undefined
  if (failed) return <div><p role="alert">This browser could not decode the recordings on a shared clock. Use raw playback below. Loudness matching is unavailable.</p>
    <audio controls preload="metadata" src={pair[side].assetUrl} /></div>
  return <div className={room ? 'room-transport' : 'score-row'}>
    <button type="button" className="primary"  onClick={() => void listen()}>{state === 'idle' ? <Play size={15}/> : <Pause size={15}/>}{state === 'playing' ? 'Pause' : state === 'loading' ? 'Cancel loading' : 'Play'}</button>
    {room && <button type="button" className="room-loop" disabled={state==='loading'} aria-pressed={!!region}
      onClick={toggle}><Repeat size={15}/>Loop 8 bars</button>}
    <div className={room?'room-wave':'score-scrub'}>
    {room && <svg role="presentation" viewBox="0 0 1024 100" preserveAspectRatio="none">
      {region && <rect x={region[0]*1024/duration} width={(region[1]-region[0])*1024/duration} height={100} fill="#efbe8c33"/>}
      <path d={Array.from(room.wave,(v,i)=>{
        const h=Math.max(1,Math.min(48,Math.sqrt(v)*54))
        return 'M'+(2*i+1)+' '+(50-h).toFixed(1)+'v'+(2*h).toFixed(1)
      }).join('')} stroke="#85b4a9" strokeWidth="1.28"/>
      <line x1={position/duration*1024} x2={position/duration*1024} y1="0" y2="100" stroke="#ffd5a1" strokeWidth="3"/>
    </svg>}
    <input aria-label="Listening position"  type="range" min={0} max={duration} step={0.01} value={position} disabled={state === 'loading'} onChange={e => {
      const at = Number(e.target.value)
      jump(at)
    }}/></div>
    <span>{clock(position)} / {clock(duration)}</span>
    {room && <div className="room-cues">{room.cues.map(({name,time},i)=>
      <button type="button" key={i} disabled={state==='loading'} onClick={()=>jump(time)}>
        <span>{clock(time)}</span> {name}
      </button>)}</div>}
  </div>
}
