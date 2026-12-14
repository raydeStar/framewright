import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest

sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'tools'/'score'))
import numpy as np
import soundfile as sf
from arrange import arrange, chord, melody
from mix import match, meter
from performance import check_score, render
from score_io import midi
from score_tool import bounce, frozen_score, digest, reference_levels


def plan():
    return {'tempo':180,'title':'Check','meter':'4/4','key':'D minor',
            'sections':[{'bars':1,'chords':['Dm'],'type':'duet','melody':'D5 A4/2 R'}]}


def passage():
    return {'version':1,'beats':4,'tempo':180,'tracks':{
        'piano':[[0,65,.48,69,'pedal'],[1,72,.2,61]],
        'cello':[[0,50,.91,69],[1,53,1,60,'legato']],
        'guitar':[[1,43,.6,76,'palm'],[2,50,.6,80]],
        'drums':[[0,36,.6,92],[1,38,.5,92],[1,42,.45,72],[2,49,.6,80]],
        'bass':[[0,38,.8,92]]}}


class TestScore(unittest.TestCase):
    def test_plan_and_midi(self):
        result=frozen_score(plan())
        self.assertIn('"Dm"',result['abc'])
        self.assertEqual(result['score']['beats'],4)
        self.assertEqual(melody('Bb3/2 | C#4 R'),[(58,2),(61,1),(None,1)])
        self.assertEqual(chord('Dm/A'),(2,(0,3,7),9))
        self.assertEqual(midi(passage())[:14],b'MThd\0\0\0\6\0\1\0\6\1\xe0')
        self.assertEqual(midi(passage()).count(b'MTrk'),6)

    def test_bad_inputs(self):
        for invalid in ({'tempo':0},{'beats':9999},{'tracks':{'drums':[[0,37,1,100,'oops']]}},
                        {'tracks':{'piano':[[0,50,-1,90]]}},{'tracks':{'piano':[[0,50,1,200]]}}):
            with self.assertRaises(ValueError):
                check_score(passage()|invalid)
        with self.assertRaises(ValueError):
            frozen_score(plan(),passage()|{'beats':3})
        with self.assertRaises(ValueError):
            melody('improvise something')
        with self.assertRaises(ValueError):
            meter(np.zeros((48000,2)))

    def test_replay_and_independence(self):
        score=passage()
        stems={}
        a=render(score,stems=lambda name,x:stems.update({name:x}))
        b=render(score)
        self.assertTrue(np.array_equal(a,b))
        self.assertEqual(a.shape,(64000,2))
        self.assertTrue(np.all(np.isfinite(a)))
        self.assertTrue(all(x.std()>.0001 for x in stems.values()))
        self.assertFalse(np.allclose(stems['guitar'][:,0],stems['guitar'][:,1]))
        del score['tracks']['piano']
        remaining={}
        render(score,stems=lambda name,x:remaining.update({name:x}))
        for name,x in remaining.items():
            np.testing.assert_array_equal(x,stems[name])

    def test_dry_to_room_comparison(self):
        dry=render(arrange(plan()),{'room':0,'glue':False})
        room=render(arrange(plan()),{'room':.7,'glue':True})
        self.assertGreater(np.std(room-dry),.001)
        levels=[meter(x) for x,m in match([dry,room*.06])]
        self.assertLess(abs(levels[0]['lufs']-levels[1]['lufs']),.06)
        self.assertLess(max(x['truePeakDb'] for x in levels),-1.49)

    def test_reference_measures_the_selected_window_without_writing(self):
        with TemporaryDirectory() as d:
            src=Path(d)/'reference.wav'
            tone=.12*np.sin(np.arange(88200)*440*2*np.pi/44100)
            tone[44100:]*=4
            sf.write(src,tone,44100)
            before=digest(src)
            measured=reference_levels(src,48000)
            self.assertGreater(reference_levels(src,96000)['lufs']-measured['lufs'],7)
            self.assertAlmostEqual(measured['truePeakDb'],20*np.log10(.12),delta=.05)
            with self.assertRaises(ValueError):
                reference_levels(src,144000)
            self.assertEqual(digest(src),before)

    def test_master_and_parts_reopen(self):
        with TemporaryDirectory() as d:
            root=Path(d)
            report=bounce(passage(),{'seed':710},root)
            self.assertEqual(json.loads((root/'receipt.json').read_text()),report)
            master=sf.info(root/'master.flac')
            self.assertEqual((master.frames,master.samplerate,master.channels,master.subtype),(64000,48000,2,'PCM_24'))
            for name,row in report['parts'].items():
                self.assertEqual(sf.info(root/(name+'.wav')).frames,master.frames)
                self.assertEqual(digest(root/(name+'.wav')),row['sha256'])


if __name__=='__main__':
    unittest.main()
