"""One bounded offline plan or render. No shell, network, GPU or model install."""
import hashlib
import json
import os
from pathlib import Path
import sys

sys.path.insert(0,str(Path(__file__).resolve().parent))
for key in ('OMP_NUM_THREADS','OPENBLAS_NUM_THREADS','MKL_NUM_THREADS'):
    os.environ[key]='1'
os.environ['CUDA_VISIBLE_DEVICES']=''
import numpy as np
import scipy
import soundfile as sf
from arrange import arrange
from mix import match, meter
from performance import SR, check_score, render
from score_io import abc, midi

VERSION='score-1'


def dump(path,data):
    path.write_text(json.dumps(data,ensure_ascii=False,allow_nan=False,indent=2),encoding='utf8')


def digest(path):
    with path.open('rb') as file:
        return hashlib.file_digest(file,'sha256').hexdigest()


def frozen_score(document, source=None):
    if source is None:
        score=arrange(document)
    else:
        check_score(source)
        num,den = map(int,document['meter'].split('/'))
        if (source['tempo']!=document['tempo'] or
                abs(source['beats']-sum(s['bars'] for s in document['sections'])*4*num/den)>.001):
            raise ValueError('The imported notes must match the tempo and length of the lead sheet.')
        score={'version':1,'tempo':source['tempo'],'beats':source['beats'],
               'meter':document['meter'],'tracks':source['tracks']}
        markers=[]
        at=0.
        for s in document['sections']:
            markers.append({'beat':at,'bars':s['bars'],'name':s['type'],'chords':s['chords']})
            at+=s['bars']*num*4/den
        score['sections']=markers
    return {'engine':VERSION,'score':score,'abc':abc(score,document)}


def bounce(score,options,folder,bank=None):
    """Keep isolated parts floating point, with sample zero aligned to the master."""
    check_score(score)
    takes = {}
    def stem(name,pcm):
        path = folder/(name+'.wav')
        sf.write(path,pcm,SR,subtype='FLOAT')
        takes[name]={'sha256':digest(path),'frames':len(pcm),'notes':len(score['tracks'][name])}
    dump(folder/'score.json',score)
    (folder/'score.mid').write_bytes(midi(score))
    result=render(score,options,stems=stem,samples=bank,
                  progress=lambda s:print(s,flush=True))
    pcm,levels=next(match([result],target=-18,ceiling=-1.6))
    if not np.all(np.isfinite(pcm)) or np.max(np.abs(pcm))>=1:
        raise ValueError('Rejected a non-finite or clipped performance.')
    master=folder/'master.flac'
    sf.write(master,pcm,SR,subtype='PCM_24')
    report={'engine':VERSION,'seed':options['seed'],'sampleRate':SR,'frames':len(pcm),
            'levels':levels,'parts':takes,'scoreSha256':digest(folder/'score.json'),
            'midiSha256':digest(folder/'score.mid'),'masterSha256':digest(master),
            'renderSettings':options,'bank':{k:v.identity for k,v in (bank or {}).items()}}
    dump(folder/'receipt.json',report)
    return report


def reference_levels(path, frames):
    """Meter just the overlapping passage from sample zero. Never write to the asset."""
    if type(frames) is not int or not SR*.4 <= frames <= SR*360:
        raise ValueError('Invalid comparison length.')
    try:
        with sf.SoundFile(path, mode='r') as source:
            rate = source.samplerate
            if (rate not in (32000,44100,48000,88200,96000) or source.channels not in (1,2)
                    or len(source)>rate*360 or len(source)/rate < frames/SR-.025):
                raise ValueError('Select mono or stereo audio covering the passage, up to six minutes.')
            pcm=source.read(round(frames*rate/SR),dtype='float32',always_2d=True)
    except sf.SoundFileError as error:
        raise ValueError('The reference could not be decoded. Try a WAV or FLAC file.') from error
    if not np.all(np.isfinite(pcm)):
        raise ValueError('The reference has invalid audio samples.')
    if rate!=SR:
        pcm=scipy.signal.resample_poly(pcm, SR,rate,axis=0)
    if pcm.shape[1]==1:
        pcm=np.repeat(pcm,2,axis=1)
    return meter(pcm[:frames])


def main(args):
    if args==['probe']:
        print(json.dumps({'engine':VERSION,'numpy':np.__version__,'scipy':scipy.__version__,
                          'soundfile':sf.__version__,'rate':SR}))
        return
    if len(args)!=3 or args[0] not in ('plan','render','measure'):
        raise ValueError('Use probe, or plan / render / measure with request.json and a new output directory.')
    src=Path(args[1])
    folder=Path(args[2])
    if src.stat().st_size>2_000_000:
        raise ValueError('Score input exceeds the two megabyte limit.')
    packet=json.loads(src.read_text(encoding='utf-8-sig'))
    folder.mkdir(parents=True,exist_ok=False)
    if args[0]=='measure':
        dump(folder/'levels.json',reference_levels(packet['path'],packet['frames']))
    elif args[0]=='plan':
        dump(folder/'plan.json',frozen_score(packet['composition'],packet.get('score')))
    elif args[0]=='render':
        bounce(packet['score'],packet['options'],folder)


if __name__=='__main__':
    try:
        main(sys.argv[1:])
    except ValueError as problem:
        print(str(problem)[:225],file=sys.stderr)
        sys.exit(2)
    except (TypeError,IndexError,KeyError,ZeroDivisionError,OverflowError,AttributeError):
        print('Invalid score, part or control value.',file=sys.stderr)
        sys.exit(2)
