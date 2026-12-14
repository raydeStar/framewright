"""Seeded performance from explicit quarter-note events, independent of the composition source."""
import math
from dataclasses import dataclass
from functools import lru_cache

import numpy as np

from voices import SR, piano, cello, pluck, resonate
from mix import finalize

INSTRUMENTS = ('piano','cello','guitar','bass','drums')
STYLES = ('normal','pedal','dry','short','staccato','accent','arco','legato','slide',
          'pizz','pizzicato','spiccato','pick','mute','palm','open','ghost','rim','roll')
LEVELS = dict(piano=.182, cello=.198, guitar=.181, bass=.245, drums=.46)
SEND = dict(piano=.53, cello=.74, guitar=.25, bass=.05, drums=.32)
PAN = dict(piano=-.08,cello=.195,guitar=0,bass=0,drums=0)
MAX_SECONDS = 360


@dataclass(frozen=True)
class Event:
    beat: float
    key: int
    length: float
    velocity: int
    style: str = 'normal'


def check_score(score):
    if not isinstance(score,dict) or score.get('version')!=1:
        raise ValueError('Expected a version 1 score.')
    def bounded(n,lo,hi):
        return type(n) in (int,float) and math.isfinite(n) and lo<=n<=hi
    if not bounded(score.get('tempo'),30,300):
        raise ValueError('Tempo must be 30 to 300 BPM.')
    limit = score.get('beats')
    if not bounded(limit,1,1800) or limit*60/score['tempo']>MAX_SECONDS:
        raise ValueError('Use a positive score length up to six minutes.')
    tracks = score.get('tracks')
    if not isinstance(tracks,dict) or not 1<=len(tracks)<=len(INSTRUMENTS):
        raise ValueError('Select one or more instrument parts.')
    result = {}
    total = 0
    for name,rows in tracks.items():
        if name not in INSTRUMENTS or not isinstance(rows,list) or not 1<=len(rows)<=8000:
            raise ValueError('Unknown instrument, empty part or too many notes.')
        events = []
        for i,row in enumerate(rows):
            if (not isinstance(row,list) or len(row) not in (4,5) or not bounded(row[0],0,limit)
                    or row[0]>=limit or type(row[1]) is not int or not 21<=row[1]<=108
                    or not bounded(row[2],.01,32) or type(row[3]) is not int
                    or not 1<=row[3]<=127 or (len(row)==5 and row[4] not in STYLES)):
                raise ValueError(f'Invalid {name} note at row {i+1}.')
            events.append(Event(*row))
            total += row[2]*60/score['tempo']+.1
        result[name] = sorted(events,key=lambda e:e.beat)
    if total > 6000 or sum(map(len,result.values()))>14000:
        raise ValueError('This arrangement exceeds the offline render budget.')
    return result


def pan_to(buf, pos, y, pan, level):
    n = min(len(buf)-pos,len(y))
    if n<=0:
        return
    angle = min(1,max(0,(pan+1)/2))*math.pi/2
    buf[pos:pos+n,0] += y[:n]*(level * math.cos(angle))
    buf[pos:pos+n,1] += y[:n]*(level * math.sin(angle))


@lru_cache(maxsize=96)
def struck(key, hold, velocity, variant, damp):
    # Limit cache to shared excitation models. Dynamics, duration and the
    # particular wire course remain part of the key.
    return piano(key, hold, velocity, np.random.default_rng(variant + key*731), pedal=damp)


def play_part(name, notes, count, step, seed, feeling, samples=None):
    rng = np.random.default_rng(seed)
    out = np.zeros((count,2),dtype='f')
    prior = None
    for i,ev in enumerate(notes):
        sec = step * ev.beat
        hold = max(.028, step*ev.length)
        vel = min(1., max(.08, ev.velocity/127 + feeling*.013*rng.normal()))
        pan = PAN[name]
        if ev.style=='accent':
            vel = min(1.,vel*1.13)
        short = ev.style in ('spiccato','staccato','short')
        # Neighbouring attacks breathe together. Keep downbeats near the grid.
        offset = feeling * (math.sin(.79*ev.beat)*.005 + np.clip(rng.normal(),-2,2)*.0032)
        if name=='piano':
            pan += .37*np.clip((ev.key-62)/32,-1,1)
            offset += feeling * (ev.key-62)*.00041
        pos = max(0,round((sec+offset)*SR))
        if short:
            hold *= .63
        if prior and ev.beat-prior.beat-prior.length<=.15:
            previous = prior.key
        else:
            previous = None
        prior = ev
        if samples is not None and name in samples:
            y = samples[name].play(ev,hold,vel,rng)
            pan_to(out,pos,y,pan,1)
        elif name=='piano':
            damp = .08 if ev.style=='dry' or short else .74 if ev.style=='pedal' else .38
            keyvel = max(.0625,round(vel*16)/16)
            y = struck(ev.key,round(hold,2),keyvel,int(rng.integers(2)),damp)
            pan_to(out,pos,y,pan,vel/keyvel)
        elif name=='cello':
            y = cello(ev.key,hold,vel,rng,articulation=ev.style,previous=previous)
            pan_to(out,pos,y,pan,1)
        elif name=='bass':
            y = pluck(ev.key,hold,vel,rng,articulation=ev.style)
            pan_to(out,pos,y,0,1)
        else:
            from rhythm import hit
            hit(out,pos,ev,name,hold,vel,rng,feeling)
    if name in ('piano','cello'):
        for c in range(2):
            out[:,c] = resonate(out[:,c],name)
    else:
        from rhythm import amplify
        out = amplify(out,name)
    return out


def render(score, options=None, *, stems=None, samples=None, progress=None):
    tracks = check_score(score)
    opts = dict(seed=1729, room=.35, feeling=.78, glue=True, gains={})
    opts.update(options or {})
    seed = opts['seed']
    if (type(seed) is not int or not 0<=seed<=2147483647 or not 0<=opts['room']<=1
            or not 0<=opts['feeling']<=1 or not isinstance(opts['gains'],dict)):
        raise ValueError('Check performance and room controls.')
    step = 60/score['tempo']
    count = round(SR*step*score['beats'])
    if count < .4*SR:
        raise ValueError('Render at least 400 ms.')
    dry = np.zeros((count,2),dtype='f')
    send = np.zeros(count,dtype='f')
    for index,name in enumerate(INSTRUMENTS):
        if name not in tracks:
            continue
        gain = opts['gains'].get(name,0)
        if not -60<=gain<=12:
            raise ValueError('Part gain must be -60 through 12 dB.')
        if progress:
            progress(name)
        part = play_part(name,tracks[name],count,step,seed + index*3001,opts['feeling'],samples)
        part *= LEVELS[name]*10**(gain/20)
        if stems:
            stems(name, part)
        dry += part
        send += (part[:,0]+part[:,1])*(SEND[name]*.5)
        del part
    if progress:
        progress('room')
    return finalize(dry,send,seed,opts['room'],opts['glue'])
