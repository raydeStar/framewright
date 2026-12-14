// Audio imports such as WAV and MP3 can arrive without a duration in the catalog.
// The player reads their metadata before decoding. The CPU tool checks file frames.
export function canAudition(a:{kind:string;bytes:number;isArchived:boolean;durationSeconds?:number|null}, minimum=.4) {
  return a.kind==='Audio' && !a.isArchived && a.bytes<=160000000 &&
    (a.durationSeconds==null || (a.durationSeconds>=minimum && a.durationSeconds<=360))
}

/** Measure decoded stereo PCM at 48 kHz, including only the common playable window.
 * The 400 ms K-weighted blocks and relative gate follow tools/score/mix.py.
 * Playback uses attenuation only. The exported file is never processed here. */
export function measureRecording(channels: Float32Array[], frames: number) {
  if (frames < 19200 || channels.length < 1 || channels.length > 2 || channels.some(c => c.length < frames)) {
    throw new Error('Select mono or stereo music with at least 0.4 seconds in common.')
  }
  const blocks = new Float64Array(Math.floor(frames / 4800))
  const peaks = new Float32Array(512)
  let peak = 0
  for (const channel of channels) {
    let x1 = 0, x2 = 0, a1 = 0, a2 = 0, b1 = 0, b2 = 0
    for (let i = 0; i < frames; i++) {
      const x = channel[i]
      const a = 1.53512485958697*x - 2.69169618940638*x1 + 1.19839281085285*x2
        + 1.69065929318241*a1 - .73248077421585*a2
      const b = a - 2*a1 + a2 + 1.99004745483398*b1 - .99007225036621*b2
      x2 = x1; x1 = x; a2 = a1; a1 = a; b2 = b1; b1 = b
      const slot = Math.floor(i / 4800)
      if (slot < blocks.length) blocks[slot] += b*b
      const pixel = Math.floor(i * peaks.length / frames)
      peaks[pixel] = Math.max(peaks[pixel], Math.abs(x))
      peak = Math.max(peak, Math.abs(x))
    }
  }
  const powers: number[] = []
  const scale = channels.length === 1 ? 2 : 1
  for (let j=3;j<blocks.length;j++) {
    const power = (blocks[j]+blocks[j-1]+blocks[j-2]+blocks[j-3])*scale/19200
    if (power > 10**((-70+.691)/10)) powers.push(power)
  }
  if (!powers.length || !Number.isFinite(peak)) throw new Error('One recording has no measurable audio in this passage.')
  const mean = (xs: number[]) => xs.reduce((a,b)=>a+b,0)/xs.length
  const gate = mean(powers)/10
  const lufs = -.691+10*Math.log10(mean(powers.filter(p=>p>gate)))
  return {lufs, peakDb:20*Math.log10(peak), peaks}
}

export function balance(levels: { lufs: number; peakDb: number }[]) {
  const target = Math.min(-18, ...levels.map(l=>Math.min(l.lufs,l.lufs-l.peakDb-2)))
  return {target, gains:levels.map(l=>10**((target-l.lufs)/20))}
}

export function cursor(at: number, duration: number, loop?: [number, number]) {
  if (!loop || at < loop[1]) return Math.min(duration,Math.max(0,at))
  return loop[0] + (at-loop[0])%(loop[1]-loop[0])
}

export function eightBars(at:number, duration:number, tempo:number, meter:string): [number,number] {
  const [top,bottom]=meter.split('/').map(Number)
  const length = Math.min(duration, 8*top*4/bottom*60/tempo)
  const start = Math.min(duration-length,Math.max(0,at))
  return [start,start+length]
}
