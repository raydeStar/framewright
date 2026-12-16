"""The CI orchestra has one very obliging sine wave. No external library is needed."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import sys
import unittest

import numpy as np
import soundfile as sf

sys.path.insert(0, str(Path(__file__).resolve().parents[2]/'tools'/'score'))
from instrument_bank import Bank, checked, describe, index, INDEX
from orchestration import orchestrate
from sampled import validate
from score_tool import bounce, digest, frozen_score
from sketch import sketch


def write(path, freq, sr=44100):
    t = np.arange(sr)/sr
    path.parent.mkdir(parents=True, exist_ok=True)
    sf.write(path, .27*np.sin(t*freq*2*np.pi)*np.exp(-t*3), sr)


class TestPlayers(unittest.TestCase):
    def setUp(self):
        self.temp = TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.pickup = self.root/'pickup/Samples/electric'
        for name in ('a2_vl2_rr1_2', 'a2_release_rr2_2', 'mute_string5_rr1_2'):
            write(self.pickup/(name+'.wav'), 110)
        _, _, self.sha = index(self.root)

    def test_pickup_index_and_octaves(self):
        self.assertEqual(describe(Path('pickup/Samples/electric/db3_vl4_rr3_2.wav')), ('pickup',49,4,3))
        self.assertEqual(describe(Path('grand/Samples/C4v14.flac'))[:3], ('grand',60,14))
        self.assertEqual(describe(Path('hall/Strings/Cello Section/susvib/Cello_C3_v1.wav'))[1],60)
        self.assertEqual(describe(Path('hall/Strings/Harp/Harp_C4_v1.wav'))[1],60)
        bank = Bank(self.root,self.sha)
        self.assertEqual(bank.banks,['electric'])
        with self.assertRaises(ValueError):
            validate({'ensemble':'flight'},bank)
        with self.assertRaises(ValueError):
            validate({'ensemble':'concert','guitarTone':'drive'},bank)
        with self.assertRaises(ValueError):
            validate({'guitarTone':'crunch'},None)
        with self.assertRaises(ValueError):
            checked(self.root,'../unsafe.wav')

    def test_changed_sample_or_index_fails_closed(self):
        write(self.pickup/'a2_vl2_rr1_2.wav',220)
        with self.assertRaisesRegex(ValueError,'recording changed'):
            Bank(self.root,self.sha).play('pickup',45,.25)
        (self.root/INDEX).write_text('{}')
        with self.assertRaisesRegex(ValueError,'bank changed'):
            Bank(self.root,self.sha)

    def test_guitar_swap_preserves_unrelated_stems_and_replays(self):
        score = {'version':1,'tempo':120,'beats':4,'meter':'4/4','tracks':{
            'piano':[[0,65,.6,70,'pedal']],
            'guitar':[[0,45,.38,78,'palm'],[1,45,.74,67],[2,45,.69,82]]}}
        opts = dict(room=.33,feeling=.8,glue=True,seed=241,gains={'piano':-1.7})
        stock=bounce(score,opts,self.root)
        guitars=set()
        for tone in ['clean','crunch','drive','drive']:
            rep=bounce(score,opts|{'guitarTone':tone},self.root,Bank(self.root,self.sha))
            self.assertEqual(rep['parts']['piano']['pcmSha256'],stock['parts']['piano']['pcmSha256'])
            self.assertEqual(rep['scoreSha256'],stock['scoreSha256'])
            self.assertEqual(rep['performanceSha256'],digest(self.root/'performance.json'))
            self.assertEqual(len(rep['bank']['samples']),3)
            audio,sr=sf.read(self.root/'guitar.wav')
            self.assertEqual(sr,48000)
            self.assertEqual(audio.shape,(96000,2))
            self.assertGreater(np.std(audio[:,0]-audio[:,1]),1e-4)
            self.assertTrue(np.isfinite(audio).all())
            guitars.add(rep['parts']['guitar']['pcmSha256'])
        self.assertEqual(len(guitars),3)
        self.assertNotIn(stock['parts']['guitar']['pcmSha256'],guitars)

    def test_heavy_guitars_follow_the_chart_and_leave_the_duet_unplayed(self):
        for name in ('d4_vl2_rr1_2','d4_release_rr2_2','a4_vl2_rr2_2','a4_release_rr2_2'):
            write(self.pickup/(name+'.wav'),330)
        _,_,signature=index(self.root)
        doc={'tempo':144,'title':'Resolve','key':'D minor','meter':'4/4',
             'sections':[dict(bars=1,chords=['Dm'],type='duet',melody=''),
                         dict(bars=3,chords=['Dm','Bb','F'],type='chorus',melody='')]}
        score=frozen_score(doc)['score']
        original=json.dumps(score)
        opts=dict(room=.18,feeling=.7,glue=True,seed=653,gains={},guitarTone='heavy')
        report=bounce(score,opts,self.root,Bank(self.root,signature))
        played=json.loads((self.root/'performance.json').read_text())['tracks']
        self.assertEqual(json.dumps(score),original)
        self.assertTrue(all(n[0]>=4 for n in played['lead']+played['guitar']))
        self.assertEqual([k[1] for k in played['guitar'] if k[0] in (4,8,12)],[38,34,41])
        self.assertEqual(played['piano'],sorted(score['tracks']['piano'],key=lambda row:row[0]))
        self.assertIn(b'lead',(self.root/'score.mid').read_bytes())
        self.assertGreater(report['parts']['lead']['notes'],2)
        self.assertGreater(np.std(sf.read(self.root/'lead.wav')[0]),.001)
        stack=bounce(score,opts|{'guitarTone':'stack'},self.root,Bank(self.root,signature))
        self.assertEqual(report['performanceSha256'],stack['performanceSha256'])
        self.assertEqual(report['parts']['drums']['pcmSha256'],stack['parts']['drums']['pcmSha256'])
        for part in ('lead','guitar'):
            self.assertNotEqual(report['parts'][part]['pcmSha256'],stack['parts'][part]['pcmSha256'])

    def test_meter_and_harmony_drive_the_desks(self):
        for meter in ['3/4','6/8']:
            doc={'tempo':132,'title':'Waltz','key':'G','meter':meter,
                 'sections':[dict(bars=4,chords=['G','C','D','G'],type='rock',melody='')]}
            score=frozen_score(doc)['score']
            desks=orchestrate(score)
            self.assertEqual([n.beat for n in desks['contrabass']],[0,3,6,9])
            self.assertEqual([n.key%12 for n in desks['contrabass']],[7,0,2,7])
            self.assertTrue(all(0<=n.beat<12 for events in desks.values() for n in events))

    def test_sketch_audio_is_read_only(self):
        path=self.root/'source.wav'
        t=np.arange(96000)/48000
        x=sum(.23*np.sin(2*np.pi*f*t) for f in [261.63,329.63,392])
        sf.write(path,x,48000)
        before=digest(path)
        result=sketch(path,120)
        self.assertEqual(result['sections'][0]['chords'],['C'])
        self.assertEqual(digest(path),before)
        with self.assertRaises(ValueError):
            sketch(path,0)
        sf.write(path,x*0,48000)
        with self.assertRaises(ValueError):
            sketch(path)
