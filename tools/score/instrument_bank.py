"""Index trusted recordings once, outside the studio. Rendering only reads the pinned files."""
from __future__ import annotations

import hashlib
import json
from pathlib import Path
import re
import sys
from functools import lru_cache

import numpy as np
from scipy import signal
import soundfile as sf

RATE = 48000
INDEX = 'framewright-bank.json'
SECTIONS = {
    'Strings/Cello Section/susvib': 'cello',
    'Strings/Cello Section/spic': 'cello-short',
    'Strings/Viola Section/susvib': 'viola',
    'Strings/Viola Section/spic': 'viola-short',
    'Strings/Violin Section/susVib': 'violin',
    'Strings/Violin Section/Spic': 'violin-short',
    'Strings/Solo Contrabass/SusVib': 'contrabass',
    'Strings/Harp': 'harp',
    'Brass/F Horn/sus': 'horn',
    'Woodwinds/Flute/susvib': 'flute',
}
HITS = {'bdrum_f_1':'bass-drum','bdrum_f_2':'bass-drum',
        'snare1_f_1':'snare','snare1_f_2':'snare','snare1_f_3':'snare',
        'susp_hit_softmall_mp':'cymbal','susp_hit_softmall_f':'cymbal',
        'susp_hit_softmall_roll2_cresc':'roll'}
CREDITS = {
    'grand': 'Salamander Grand Piano v3 by Alexander Holm, CC BY 3.0 https://creativecommons.org/licenses/by/3.0/ https://github.com/sfzinstruments/SalamanderGrandPiano',
    'hall': 'VSCO 2 Community Edition, Versilian Studios / Sam Gossner and contributors, CC0 https://github.com/sgossner/VSCO-2-CE',
    'pickup': 'Karoryfer Shinyguitar by D. Smolken, CC0 https://github.com/sfzinstruments/karoryfer.shinyguitar',
}


def key(note):
    return 12 * (int(note[-1]) + 1) + 'C D EF G A B'.index(note[0].upper()) + note.count('#') - note.count('b', 1)


def describe(relative):
    name = relative.stem
    folder = relative.parent.as_posix()
    if folder == 'grand/Samples':
        m = re.fullmatch(r'([A-G]#?\d)v(\d+)', name)
        if m:
            return 'grand', key(m[1]), int(m[2]), 1
        if (m := re.fullmatch(r'rel(\d+)', name)):
            return 'hammer', int(m[1])+20, 1, 1
    if folder == 'pickup/Samples/electric':
        m = re.fullmatch(r'([a-g]b?\d)_(vl[1-4]|release)_rr(\d)_2', name)
        if m:
            if m[2] == 'release':
                return 'release', key(m[1]), 1, int(m[3])
            return 'pickup', key(m[1]), int(m[2][-1]), int(m[3])
        if (m := re.fullmatch(r'mute_string(\d)_rr(\d)_2', name)):
            return 'mute', int(m[1]), 1, int(m[2])
    if relative.parts[0] != 'hall':
        return None
    if name in HITS:
        return HITS[name], 0, 1, 1
    if (m := re.fullmatch(r'Timpani([13])_Hit_v3_rr([12])_Sum', name)):
        return 'timpani', 41.47 if m[1] == '1' else 49.5, 1, int(m[2])
    part = SECTIONS.get(folder[5:])
    if part and (m := re.search(r'_([A-G]#?\d)_', '_'+name)):
        # VSCO names middle C as C3, except for the harp recorded in C4 notation.
        layer = re.search(r'_v(\d)', name)
        rr = re.search(r'_rr(\d)', name, re.I)
        return part, key(m[1]) + (0 if part == 'harp' else 12), int(layer[1]) if layer else 1, int(rr[1]) if rr else 1
    return None


def checked(root, relative):
    path = (root / relative).resolve()
    if not path.is_relative_to(root) or not path.is_file() or path.stat().st_size > 40000000:
        raise ValueError('Missing or invalid sample. Check the instrument library and rebuild its index.')
    return path


def fingerprint(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def index(root):
    root = root.resolve(strict=True)
    rows = []
    for library in CREDITS:
        for file in sorted((root/library).rglob('*'), key=lambda f:f.as_posix()):
            if file.suffix.lower() not in ('.wav', '.flac'):
                continue
            rel = file.relative_to(root)
            desc = describe(rel)
            if not desc:
                continue
            path = checked(root, rel)
            with sf.SoundFile(path) as s:
                if s.channels not in (1,2) or s.samplerate not in (44100,48000) or not .03 < s.frames/s.samplerate <= 65:
                    raise ValueError('Expected mono or stereo 44.1 / 48 kHz recordings of individual notes.')
                sr = s.samplerate
                a = s.read(min(len(s),sr*3),dtype='float32',always_2d=True)
                if not np.isfinite(a).all():
                    raise ValueError('Invalid instrument recording.')
            block = sr//1000
            rms = np.sqrt((a[:len(a)//block*block].reshape(len(a)//block,-1)**2).mean(axis=1))
            top = float(np.percentile(rms,94))
            if top < 1e-6:
                continue
            attack = np.argmax(rms > top*.32)*block/sr
            rows.append([*desc, round(float(attack),5),rel.as_posix(),fingerprint(path)])
    parts = {r[0] for r in rows}
    banks = []
    if {'grand','cello'} <= parts:
        banks.append('chamber')
        if {'violin','viola','contrabass','horn','flute','harp','bass-drum','snare','timpani','cymbal','cello-short'} <= parts:
            banks.append('orchestra')
    if {'pickup','release','mute'} <= parts:
        banks.append('electric')
    if not banks:
        raise ValueError('No supported instrument sets were found. Check the sample folder layout.')
    output = root/INDEX
    temp = output.with_suffix('.tmp')
    temp.write_bytes(json.dumps(dict(version=1,banks=banks,samples=rows),separators=(',',':')).encode())
    temp.replace(output)
    return banks,len(rows),fingerprint(output)


class Bank:
    def __init__(self, directory, expected):
        if not directory or not expected:
            raise ValueError('Set up the instrument library before choosing recorded instruments.')
        self.root = Path(directory).resolve(strict=True)
        index_file = checked(self.root, INDEX)
        raw = index_file.read_bytes()
        if hashlib.sha256(raw).hexdigest() != expected:
            raise ValueError('The sample bank changed since this take was requested. Refresh before rendering again.')
        info = json.loads(raw)
        if info['version'] != 1:
            raise ValueError('Unsupported sample index. Rebuild the library index.')
        self.banks = info['banks']
        self.parts = {}
        self.used = {}
        for part, note, layer, rr, attack, path, hash_value in info['samples']:
            self.parts.setdefault(part, []).append((note,layer,rr,attack,path,hash_value))
        # Do not let a cache hold another song's library alive.
        self.read = lru_cache(maxsize=40)(self._read)

    def _read(self, relative, digest):
        path = checked(self.root, relative)
        if fingerprint(path) != digest:
            raise ValueError('A recording changed after indexing. Rebuild the sample bank before rendering.')
        with sf.SoundFile(path) as s:
            if s.samplerate not in (44100,48000) or s.channels not in (1,2) or len(s)>65*s.samplerate:
                raise ValueError('Unsupported recording format.')
            x = s.read(12*s.samplerate,dtype='float32',always_2d=True)
            if s.samplerate==44100:
                x = signal.resample_poly(x,160,147,axis=0,window=('kaiser',8.))
        self.used[relative] = digest
        return x

    def play(self, part, note, seconds, layer=1, rr=1, detune=0., skip=0.):
        choices = self.parts.get(part)
        if not choices:
            raise ValueError('Missing instrument in the selected library: '+part)
        row = min(choices,key=lambda r:abs(r[0]-note)+.48*abs(r[1]-layer)+.12*(r[2]!=rr))
        center,_,_,attack,relative,digest = row
        recorded = self.read(relative,digest)
        shift = note-center+detune
        if abs(shift)>12:
            raise ValueError('This '+part+' part is outside the recorded range. Transpose it or choose Studio.')
        ratio = 2**(shift/12.)
        start = max(0,round(skip*RATE))
        length = min(round(seconds*RATE),int((len(recorded)-start-2)/ratio))
        if length<16:
            raise ValueError('A recording is too short for the requested articulation.')
        if ratio==1:
            a=recorded[start:start+length].copy()
        else:
            # Cubic interpolation retains the attack on a shifted pick or hammer.
            p=np.arange(length)*ratio
            n=p.astype(np.int32)
            t=(p-n).astype('f')[:,None]
            n+=start
            left=recorded[np.maximum(0,n-1)]
            a,b,c=recorded[n],recorded[n+1],recorded[n+2]
            a=a+.5*t*(b-left+t*(2*left-5*a+4*b-c+t*(3*(a-b)+c-left)))
        return a,max(0,(attack-skip)/ratio)

    def receipt(self):
        libraries = sorted({name.split('/')[0] for name in self.used})
        return {'samples':dict(sorted(self.used.items())), 'credits':[CREDITS[n] for n in libraries],
                'changes':'Selected, retuned, shaped and mixed for this score.'}


if __name__=='__main__':
    sets,count,signature = index(Path(sys.argv[1]))
    print('Indexed',count,'recordings for',', '.join(sets),signature)
