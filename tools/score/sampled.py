"""Stereo sampled players for the local score engine. All times follow the frozen score."""
import math
import numpy as np

from electric import electric, melodic_lead
from mix import compressor
from performance import INSTRUMENTS, LEVELS, SEND, play_part
from voices import SR, band, body, smooth

PAN = {'cello':.15,'viola':-.12,'violin':-.37,'contrabass':.08,'horn':.30,'flute':-.17,'harp':.35}
# Reference levels per desk, before the musician's velocity and the mix faders.
LEVEL = {'cello':-24.,'viola':-33.,'violin':-30.,'contrabass':-32.,'horn':-32.,'flute':-35.5,'harp':-31.}
SENDS = {**SEND,'viola':.73,'violin':.85,'contrabass':.27,'horn':.74,'flute':.89,'harp':.67,'percussion':.4,'lead':.38}


def validate(options, bank):
    ensemble = options.get('ensemble','studio')
    tone = options.get('guitarTone','synth')
    if ensemble not in ('studio','chamber','flight','concert') or tone not in ('synth','clean','crunch','drive','heavy','stack'):
        raise ValueError('Unknown instrument or amplifier selection.')
    needed = set()
    if ensemble!='studio':
        needed.add('chamber' if ensemble=='chamber' else 'orchestra')
    if tone!='synth':
        if ensemble=='concert':
            raise ValueError('Concert uses acoustic instruments. Choose Flight to include an electric guitar.')
        needed.add('electric')
    if needed and (not bank or not needed.issubset(bank.banks)):
        raise ValueError('This take requires a recorded instrument set that is not installed.')
    return ensemble,tone


def db(n):
    return 10**(n/20)


def pan(x,position,width=.68):
    mid=x.mean(axis=1)
    side=(x[:,0]-x[:,-1])*(.5*width)
    return np.column_stack(((mid+side)*math.sqrt(1-position),(mid-side)*math.sqrt(1+position)))


def place(out,seconds,wave):
    start=round(seconds*SR)
    lo,hi=max(0,-start),min(len(out)-start,len(wave))
    if hi>lo:
        out[start+lo:start+hi]+=wave[lo:hi]


def level(wave, target):
    rms=math.sqrt(float(np.mean(wave**2)))
    return min(35.,db(target)/max(.0001,rms))


def piano(bank, events, out, step, bar, rng, feeling):
    following={}
    for e in reversed(events):
        k,b=e.key,e.beat
        vel=np.clip(e.velocity*(1+feeling*(.04*math.sin(.39*b)+rng.normal(0,.026))),12,122)
        struck=e.length*step
        gap=(following.get(k,1e6)-b)*step
        following[k]=b
        pedal=min((bar-b%bar)*step-.04,struck+.65,1.9) if e.style=='pedal' else 0
        hold=max(.04,min(gap-.045,max(pedal,struck)))
        release=.58 if k<60 else .82
        layer=round(.14*vel-1.8)
        a,onset=bank.play('grand',k,hold+release+.025,layer)
        # Player's right is the audience's left. Keep the microphones in stereo.
        a=pan(a[:,::-1],.145,.66)
        lead=vel>=60 and k>=55
        target=-30.1+23*math.log10(vel/64)+(1.5 if lead else -1.4)
        a*=level(a[round(.012*SR):round(.31*SR)] if len(a)>900 else a,target)
        t=np.arange(len(a),dtype='f')/SR
        a*=(smooth(t/.002)*np.exp(-np.maximum(t-hold-.009,0)*(4.4/release))*smooth((t[-1]-t)/.074))[:,None]
        time=b*step+feeling*(.005*math.sin(.78*b)+(k-58)*.00037+rng.normal(0,.0028))
        time=max(0,time+.012-min(onset,.022))
        place(out,time,a)
        if 'hammer' in bank.parts and 24<=k<=77 and gap>hold+.16:
            r,_=bank.play('hammer',k,.235)
            r=pan(r,0,.3)
            r*=level(r,-62+(vel-62)*.05)
            t=np.arange(len(r),dtype='f')/SR
            place(out,time+struck,r*(smooth(t/.003)*smooth((t[-1]-t)/.08))[:,None])
    for c in range(2):
        out[:,c]=body(band(out[:,c],34,17800),[(211,185,-1.5),(525,360,-.65),(3560,2350,.7)])
    return compressor(out,-26,1.35,.033,.197)


def orchestral(bank,part,events,out,step,rng,feeling):
    for i,e in enumerate(events):
        b,k=e.beat,e.key
        loud=e.velocity>=67
        short=e.style in ('short','staccato','spiccato','pizz','pizzicato')
        attack=e.style not in ('legato','slide')
        duration=e.length*step
        if part=='cello' and i+1<len(events):
            duration=max(.04,min(duration,(events[i+1].beat-b)*step-.027))
        vol=LEVEL[part]+20*math.log10(max(.06,e.velocity/(61 if part=='cello' else 82)))
        vol+=feeling*(.85*math.sin(b*.39)+rng.normal(0,.36))
        at=b*step+rng.normal(0,.007)*feeling
        name=part+'-short' if short and part+'-short' in bank.parts else part
        if short or part=='harp':
            a,on=bank.play(name,k,duration+(.62 if part=='harp' else .19),2 if loud else 1,1+i%2)
            a=pan(a,PAN[part])
            t=np.arange(len(a),dtype='f')/SR
            a*=level(a[:round(.21*SR)],vol)
            place(out,at-min(on,.082),a*(smooth(t/.001)*smooth((t[-1]-t)/(.4 if part=='harp' else .129)))[:,None])
            continue
        lead=.07 if not attack else .039
        layer=3 if loud and part in ('cello','contrabass') else 2 if loud or part=='horn' else 1
        # A connected bow starts in the sound. Re-attacks retain the recorded scrape.
        if attack:
            skip=0.
        else:
            skip=.6+feeling*rng.uniform(.1,.61)
        detune=feeling*rng.normal(0,.022)
        a,on=bank.play(part,k,duration+.28,layer,detune=detune,skip=skip)
        if attack and on>.14:
            a,_=bank.play(part,k,duration+.28,layer,detune=detune,skip=on-.10)
        a=pan(a,PAN[part],.33 if part=='contrabass' else .70)
        t=np.arange(len(a),dtype='f')/SR
        shape=1-.16*np.cos(2*np.pi*np.clip(t/(duration+lead),0,1)*.86)
        rise=min(duration*.6,.12 if loud else .17)
        shape*=smooth(t/rise)*smooth((t[-1]-t)/min(.23,len(t)/SR*.48))
        a*=shape[:,None]
        a*=level(a[:round(SR*(duration+lead))],vol)
        place(out,at-lead,a)
    hp={'cello':63,'viola':110,'contrabass':37,'horn':90,'harp':98}.get(part,158)
    for c in range(2):
        out[:,c]=body(band(out[:,c],hp,14900),[(270,180,-1.35),(2780,1460,-1.1)])
    return compressor(out,-25,1.45,.038,.21)


def percussion(bank,events,out,step):
    for i,e in enumerate(events):
        if e.style=='roll':
            name,k,limit='timpani',e.key,-16
        elif e.key==36:
            name,k,limit='bass-drum',0,-12.6
        elif e.key==38:
            name,k,limit='snare',0,-15.5
        else:
            name,k,limit='cymbal',0,-22
        a,attack=bank.play(name,k,2.2 if not k else 1.25,rr=1+i%2)
        a=pan(a,-.3 if name=='cymbal' else .065)
        a*=min(32.,db(limit)*e.velocity/89/max(abs(a).max(),.001))
        t=np.arange(len(a),dtype='f')/SR
        place(out,e.beat*step-min(.12,attack),a*(smooth(t/.00055)*smooth((t[-1]-t)/.27))[:,None])
    return out


def perform(bank, options, tracks, extra, count, step, bar, stems, progress):
    from mix import finalize
    ensemble,tone=validate(options,bank)
    dry=np.zeros((count,2),dtype='f')
    send=np.zeros(count,dtype='f')
    for index,name in enumerate([*INSTRUMENTS,*extra]):
        sampled=ensemble!='studio' and name in ('piano','cello')
        if (name not in tracks and name not in extra) or (ensemble=='concert' and name in ('guitar','bass','drums')):
            continue
        events=extra.get(name) or tracks[name]
        if progress:
            progress(name)
        seed=options['seed']+index*3001
        rng=np.random.default_rng(seed)
        feeling=options['feeling']
        scale=1.
        if name=='guitar' and tone!='synth':
            part=electric(bank,events,count,step,seed,feeling,'drive' if tone=='heavy' else tone)
        elif name=='lead':
            part=melodic_lead(bank,events,count,step,options['seed']+19001,feeling,stacked=tone=='stack')
        elif name in extra or sampled:
            out=np.zeros_like(dry)
            if name=='piano':
                part=piano(bank,events,out,step,bar,rng,feeling)
            elif name=='percussion':
                part=percussion(bank,events,out,step)
            else:
                part=orchestral(bank,name,events,out,step,rng,feeling)
        else:
            part=play_part(name,events,count,step,seed,feeling)
            scale=LEVELS[name]
        gain=options['gains'].get(name,0)
        if not -60<=gain<=12:
            raise ValueError('Invalid part gain.')
        part*=scale*10**(gain/20)
        if stems:
            stems(name,part)
        dry+=part
        send+=part.mean(axis=1)*SENDS[name]
        del part
    if progress:
        progress('room')
    return finalize(dry,send,options['seed'],options['room'],options['glue'])
