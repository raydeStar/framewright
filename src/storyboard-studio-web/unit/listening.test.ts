import assert from 'node:assert/strict'
import test from 'node:test'
import { balance, measureRecording, cursor, eightBars, canAudition } from '../src/listening.ts'

test('imports with no duration reach the media check while known oversized or archived files stay out', ()=>{
  const song = {kind:'Audio',bytes:7000000,isArchived:false,durationSeconds:null}
  assert.ok(canAudition(song,1))
  assert.ok(!canAudition({...song, isArchived:true}))
  assert.ok(!canAudition({...song, kind:'Video'}))
  assert.ok(!canAudition({...song, bytes:160000001}))
  assert.ok(!canAudition({...song, durationSeconds:361}))
  assert.ok(!canAudition({...song, durationSeconds:.5},1))
})

test('level matching only turns down, with stereo energy and a shared time window', () => {
  const wave = (gain:number) => Float32Array.from({length:96000},(_,i)=>gain*Math.sin(2*Math.PI*i/48))
  const quiet = wave(.1)
  quiet.fill(1,48000)
  const loud = wave(.4)
  const a = measureRecording([quiet],48000)
  const b = measureRecording([loud,loud],48000)
  assert.ok(Math.abs(b.lufs-a.lufs-20*Math.log10(4))<.001)
  // FFmpeg ebur128 for a stereo 1 kHz sine with 0.4 peak in each channel.
  assert.ok(Math.abs(b.lufs-(-8))<.1)
  const {gains,target} = balance([a,b])
  assert.ok(gains.every(g=>g>0 && g<=1))
  assert.ok(target<=-18 && Math.abs(gains[0]-4*gains[1])<.0001)
  assert.ok(Math.max(...a.peaks)<.11)
  assert.throws(()=>measureRecording([wave(0)],48000))
  assert.throws(()=>measureRecording([quiet],18000))
})

test('loop follows the score, stays inside the shortest take, and wraps without drift', () => {
  assert.deepEqual(eightBars(2,60,120,'4/4'),[2,18])
  assert.deepEqual(eightBars(4,60,120,'6/8'),[4,16])
  assert.deepEqual(eightBars(56,60,120,'3/4'),[48,60])
  assert.deepEqual(eightBars(9,10,120,'7/8'),[0,10])
  assert.equal(cursor(18,60,[2,18]),2)
  assert.equal(cursor(51.5,60,[2,18]),3.5)
  assert.equal(cursor(61,60),60)
})
