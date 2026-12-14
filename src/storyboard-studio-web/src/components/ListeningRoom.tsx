import { useEffect, useState } from 'react'
import { ChevronDown, Download, Headphones, X } from 'lucide-react'
import { studioApi } from '../api'
import { balance, canAudition, measureRecording } from '../listening'
import type { AssetSummary, MusicCompositionDocument } from '../types'
import Dialog from './Dialog'
import ScoreAudition from './ScoreAudition'
import './listeningRoom.css'

const letters = 'ABCD'
const name = (a:AssetSummary)=>a.displayName || a.originalFileName
async function checkDuration(file:Blob,signal:AbortSignal) {
  const media=new Audio()
  const url=URL.createObjectURL(file)
  try {
    const seconds=await new Promise<number>((resolve,reject)=>{
      const fail=()=>reject(Error('Could not read this recording. Try a WAV or FLAC.'))
      const timeout=setTimeout(()=>abort(),15000)
      const cleanup=()=>{
        clearTimeout(timeout)
        signal.removeEventListener('abort',abort)
      }
      const abort=()=>{cleanup();fail()}
      signal.addEventListener('abort',abort,{once:true})
      media.onloadedmetadata=()=>{cleanup();resolve(media.duration)}
      media.onerror=abort
      media.preload='metadata'
      media.src=url
      if(signal.aborted)abort()
    })
    if(!Number.isFinite(seconds) || seconds<.4 || seconds>360.025) throw Error('Choose music between 0.4 seconds and six minutes.')
  } finally {
    media.onloadedmetadata=null;media.onerror=null
    media.removeAttribute('src')
    URL.revokeObjectURL(url)
  }
}
interface Props {
  title:string
  scope:string
  initial:string[]
  labels?:Record<string,string>
  document?:MusicCompositionDocument
  pause?:()=>void
  deepLink?:boolean
}

function Transport({assets,side,select,tempo,meter,doc,at}:{
  at:number
  assets:AssetSummary[]; side:number; select:(index:number)=>void; tempo:number; meter:string; doc?:MusicCompositionDocument
}) {
  const [result,setResult]=useState<{buffers:AudioBuffer[];levels:ReturnType<typeof measureRecording>[];duration:number}>()
  const [info,setInfo]=useState('Reading recordings…')
  const [failed,setFailed]=useState(false)
  useEffect(()=>{
    const abort=new AbortController()
    const prepare=async()=>{
      if(typeof OfflineAudioContext==='undefined' || typeof AudioContext==='undefined'){
        throw Error('This browser does not support Web Audio.')
      }
      const decoder=new OfflineAudioContext(2,1,48000)
      const buffers:AudioBuffer[]=[]
      // Decode in series so four high resolution masters never need four simultaneous file copies.
      for (const a of assets) {
        if(abort.signal.aborted) return
        setInfo('Loading '+letters[buffers.length]+' · '+name(a))
        const resp=await fetch(a.contentUrl,{signal:abort.signal})
        if(!resp.ok) throw Error('One of these takes is unavailable. Select another recording.')
        const file=await resp.blob()
        if(a.durationSeconds==null) await checkDuration(file,abort.signal)
        if(abort.signal.aborted)return
        const audio=await decoder.decodeAudioData(await file.arrayBuffer())
        if(audio.duration>360.025 || audio.numberOfChannels>2) throw Error('Choose mono or stereo music up to six minutes.')
        buffers.push(audio)
      }
      if(abort.signal.aborted)return
      const frames=Math.min(...buffers.map(b=>b.length))
      const levels=buffers.map(b=>measureRecording(Array.from({length:b.numberOfChannels},(_,i)=>b.getChannelData(i)),frames))
      setResult({buffers,levels,duration:frames/48000})
    }
    void prepare().catch(e=>{if(!abort.signal.aborted){
      setFailed(true);setInfo(e instanceof Error?e.message:'Could not load these recordings.')
    }})
    return ()=>abort.abort()
  },[assets])
  if(failed)return <>
    <strong>{letters[side]} · {name(assets[side])}</strong>
    <p role="status">{info} Playing original files individually. Level matching, loops and synchronized switching are unavailable.</p>
    <audio key={assets[side].id} controls preload="metadata" src={assets[side].contentUrl}/>
    <a href={assets[side].contentUrl} download={assets[side].originalFileName}>Save original file</a>
  </>
  if(!result)return <p role="status">{info}</p>
  const {buffers,levels,duration}=result
  const {target,gains}=balance(levels)
  const [top,bottom]=meter.split('/').map(Number)
  let bar=0
  const cues=doc ? doc.sections.map(section=>{
    const time=bar*4*top/bottom*60/tempo
    bar+=section.bars
    return {name:section.type,time}
  }).filter(c=>c.time<duration) : Array.from({length:5},(_,i)=>({name:i?'':'Start',time:duration*i/5}))
  return <>
    <div className="room-line">
      <strong>{letters[side]} · {name(assets[side])}</strong>
      <span>{target.toFixed(1)} LUFS · gain matched</span>
    </div>
    <ScoreAudition key={tempo+':'+meter} pair={assets.map(a=>({id:a.id,assetUrl:a.contentUrl}))} gains={gains} side={side}
      duration={duration} room={{at,buffers,select,tempo,meter,cues,wave:levels[side].peaks}}/>
    <div className="room-line">
      <span>{buffers.some(b=>b.duration>duration+.025)?'Comparing from the start to the shortest take. ':''}
        Space to play · A–D to switch · L to loop</span>
      <a href={assets[side].contentUrl} download={assets[side].originalFileName}><Download size={14}/> Save original file</a>
    </div>
  </>
}

function Room({title,scope,initial,document:doc,close,deepLink,labels}:Props & {close:()=>void}) {
  const [choices,setChoices]=useState<AssetSummary[]>([])
  const [takes,setTakes]=useState<AssetSummary[]>([])
  const [side,setSide]=useState(0)
  const [at,setAt]=useState(0)
  const [tempo,setTempo]=useState(doc?.tempo ?? 120)
  const [meter,setMeter]=useState(doc?.meter ?? '4/4')
  const [message,setMessage]=useState('Reading project audio…')
  // Keep an open comparison fixed if another render completes in the background.
  const [selection]=useState(()=>({ids:initial,deepLink,labels,storage:(id:string)=>'framewright:listening:'+id+':'+scope}))
  useEffect(()=>{
    let live=true
    void studioApi.assets().then(list=>{
      if(!live)return
      const all=list.filter(a=>canAudition(a)).map(asset=>{
        const label=selection.labels?.[asset.id]
        return label ? {...asset,displayName:label} : asset
      })
      setChoices(all)
      setMessage(all.length?'Select a recording below.':'Import mono or stereo audio between 0.4 seconds and six minutes, up to 160 MB.')
      if(!all.length)return
      const {ids:initial,deepLink,storage}=selection
      let ids=initial
      if(deepLink)ids=new URLSearchParams(window.location.search).get('room')?.split(',') ?? initial
      else {
        try {
          const saved=JSON.parse(localStorage.getItem(storage(all[0].projectId)) ?? 'null')
          if(Array.isArray(saved)&&saved.length)ids=saved
        } catch { /* The room also works without device storage. */ }
      }
      const chosen=[...new Set(ids)].slice(0,4).map(id=>all.find(a=>a.id===id)).filter((a):a is AssetSummary=>!!a)
      setTakes(chosen)
      if(deepLink && chosen.length){
        const params = new URLSearchParams(window.location.search)
        const index = letters.indexOf(params.get('roomSide') ?? 'A')
        const seconds = Number(params.get('roomAt'))
        if(index>0 && index<chosen.length) setSide(index)
        if(Number.isFinite(seconds) && seconds>0) setAt(seconds)
        try {localStorage.setItem(storage(all[0].projectId),JSON.stringify(chosen.map(t=>t.id)))} catch { /* Session only. */ }
      }
    }).catch(()=>{if(live)setMessage('The project audio library could not be loaded.')})
    return ()=>{live=false}
  },[selection])
  const pick=(i:number,id:string)=>{
    const updated=[...takes]
    const next=choices.find(a=>a.id===id)
    if(next)updated[i]=next
    else updated.splice(i,1)
    setSide(Math.min(Math.max(0,updated.length-1),next?i:side))
    setAt(0)
    setTakes(updated)
    try {localStorage.setItem(selection.storage(choices[0].projectId),JSON.stringify(updated.map(t=>t.id)))} catch { /* Session only. */ }
  }
  return <Dialog onClose={close} labelledBy="room-title" className="listening-room">
    <div className="room-content">
      <div className="room-line room-head"><span><Headphones size={17}/> Framewright / Listening room</span>
        <button aria-label="Close listening room" onClick={close}><X size={18}/></button></div>
      <div className="room-line room-title"><h2 id="room-title">{title || 'Listening room'}</h2>
        {doc && <span>{doc.key} · {doc.tempo} BPM · {doc.meter}</span>}</div>
      <section className="room-player" aria-label="Synchronized playback">
        {takes.length ? <Transport key={takes.map(a=>a.id).join(':')} assets={takes} side={side} select={setSide}
          tempo={tempo} meter={meter} doc={doc} at={at}/> : <p role="status">{message}</p>}
      </section>
      <div className="room-line"><strong>Takes</strong><span>{typeof AudioContext==='undefined'?'Choose one recording at a time.':'Switch while playing to keep your place.'}</span></div>
      <div className="room-choices">
        {Array.from({length:Math.min(4,takes.length+1)},(_,i)=><div key={i} className="room-choice" data-on={!!takes[i]&&side===i}>
          <button type="button" onClick={()=>setSide(i)} disabled={!takes[i]} aria-pressed={!!takes[i]&&side===i}>
            <span>{letters[i]}</span><b>{takes[i]?name(takes[i]):'Add a recording'}</b>
          </button>
          <div className="room-change">
            <span aria-hidden="true">{takes[i]?'Change recording':'Browse project audio'}<ChevronDown size={14}/></span>
            <select aria-label={'Take '+letters[i]} value={takes[i]?.id ?? ''} onChange={e=>pick(i,e.target.value)}>
            <option value="">{takes[i]?'Remove take':'Project audio…'}</option>
            {choices.filter(a=>a.id===takes[i]?.id || !takes.some(t=>t.id===a.id)).map(a=>
              <option key={a.id} value={a.id}>{name(a)}</option>)}
            </select>
          </div>
        </div>)}
      </div>
      {!doc && <div className="room-line room-settings">
        <span>Set the loop length for your song</span>
        <label>Tempo<input type="number" min="30" max="300" defaultValue={tempo} onBlur={e=>{
          const bpm=Math.max(30,Math.min(300,Math.round(Number(e.target.value))||120))
          e.target.value=String(bpm);setTempo(bpm)
        }}/></label>
        <label>Meter<select value={meter} onChange={e=>setMeter(e.target.value)}>{['4/4','3/4','6/8','5/4','7/8'].map(k=><option key={k}>{k}</option>)}</select></label>
      </div>}
    </div>
  </Dialog>
}

export default function ListeningRoom(props:Props) {
  const [open,setOpen]=useState(!!props.deepLink)
  const [direct,setDirect]=useState(!!props.deepLink)
  return <>
    <button type="button" className="secondary compact" onClick={()=>{props.pause?.();setOpen(true)}}>
      <Headphones size={16}/>Listening room
    </button>
    {open && <Room {...props} deepLink={direct} close={()=>{
      setOpen(false)
      if(direct){
        setDirect(false)
        const u=new URL(window.location.href)
        for(const key of ['room','roomSide','roomAt']) u.searchParams.delete(key)
        window.history.replaceState(window.history.state,'',u)
      }
    }}/>}
  </>
}
