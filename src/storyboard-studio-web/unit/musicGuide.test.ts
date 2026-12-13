import { test } from 'node:test'
import assert from 'node:assert/strict'
import { trackTitle, readBook, stamp, clock, scoreFor, readBars, musicGuide, nowPlaying } from '../src/musicGuide.ts'
import type { MusicCompositionRevisionSummary, MusicCompositionSummary } from '../src/types.ts'

const abc = 'X:1\nM:4/4\nL:1/32\nK:Dm\nV: Vocal\n"Dm"z32|"Bb"B8=B8B8z8|\nV: Ins\nD4F4A8d8^c8|z32|\n'
const rev = {
  id: 'old', abcNotation: abc, renders: [{ assetId: 'old-audio' }],
  composition: { sections: [
    { id:'start', type:'Intro', melody:'Guitar', chords:['Dm'], bars:1, lyrics:'' },
    { id:'middle', type:'Verse', melody:'Cello', chords:['Bb'], bars:1, lyrics:'Over\nUnder' },
  ] },
} as MusicCompositionRevisionSummary

test('finds a recording by its exact render, regardless of title or current revision', () => {
  const data = [{ revisions: [{ ...rev, id: 'new', renders: [{ assetId: 'new-audio' }] }, rev] }] as MusicCompositionSummary[]
  assert.equal(scoreFor(data, 'old-audio'), rev)
  assert.equal(scoreFor(data, 'unknown'), undefined)
})

test('timestamped lyric lines, breaks, chapters and listening cues stay distinct', () => {
  const guide = readBook('Private notes\n[00:03.25]★ Drop\n[00:05.1][01:12:125]echo\n[00:09.00]\n[00:01.4]#1 Piano\n[00:00.2]start\n[99:02.2]past the end', 80)
  assert.equal(guide.description,'Private notes')
  assert.deepEqual(guide.words.map(w => [w.at,w.text]),[[.2,'start'],[5.1,'echo'],[9,''],[72.125,'echo']])
  assert.equal(guide.chapters[0].section,0)
  assert.equal(guide.moments[0].text,'Drop')
  assert.equal(stamp(59.999),'[01:00.00]')
  assert.equal(clock(61.9),'1:01')
  const description = '[ti:04 · Prelude]\r\nThe short take.'
  assert.equal(trackTitle(description),'04 · Prelude')
  assert.equal(readBook(description,40).description,'The short take.')
  assert.equal(trackTitle('A note [ti:04]'),undefined)
})

test('melody chooses the sung part or the instrumental on a rest and respects accidentals', () => {
  const bars = readBars(abc,2)
  assert.deepEqual(bars.map(b => b?.map(n => n.name)),[['D4','F4','A4','D5','C♯5'],['B♭4','B4','B4']])
  assert.equal(bars[0]?.[4].length,.25)
  assert.equal(readBars(abc.replace('D4F4','(D4F4)'),2)[0],undefined)
  assert.deepEqual(readBars(abc,3),[])
  const six = 'M:6/8\nL:1/32\nK:G\nV: Ins\nF,8f8z8|'
  assert.deepEqual(readBars(six,1)[0]?.map(n => n.midi),[54,78])
})

test('anchors follow recording time, including a seek back, with a silent tail', () => {
  const guide=musicGuide(rev,readBook('[00:00]#1 Intro\n[00:08]#2 Verse\n[00:08]Over\n[00:09]Under',10),10)
  assert.equal(guide.estimated,false)
  assert.equal(nowPlaying(guide.passages,8)?.pitch?.name,'B♭4')
  assert.equal(nowPlaying(guide.passages,9.8)?.pitch,undefined)
  assert.equal(nowPlaying(guide.passages,6)?.pitch?.name,'C♯5')
  assert.equal(nowPlaying(guide.passages,10),undefined)
  const partial=musicGuide(rev,readBook('[00:02]#1 Intro',10),10)
  assert.equal(partial.passages[1].at,6)
  const skipped=musicGuide(rev,readBook('[00:00]#1 Intro\n[00:02]Over\n[00:10]#2 Outro',10),10)
  assert.equal(skipped.passages[1].at,10)
  assert.equal(skipped.lines.length,1)
})

test('missing timestamps scale to the actual take and disclose estimates', () => {
  const guide=musicGuide(rev,readBook('A note',12),12)
  assert.equal(guide.estimated,true)
  assert.deepEqual(guide.lines.map(c=>c.at),[0,6,9])
  assert.equal(musicGuide(undefined,readBook('[00:04]hello',10),10).lines[0].text,'hello')
  assert.deepEqual(musicGuide(rev,readBook('',0),0).passages,[])
})
