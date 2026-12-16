"""Two independently picked DI performances with palm pressure and a stereo amp pair."""
import math
import numpy as np
from scipy import signal

from mix import compressor
from voices import SR, band, body, smooth


def _place(channel, at, wave):
    start = round(at*SR)
    lo,hi = max(0,-start), min(len(wave),len(channel)-start)
    if lo<hi:
        channel[start+lo:start+hi] += wave[lo:hi]


def _pick(bank, e, hand, tone, rr, rng, feel, hold):
    muted = e.style in ('mute','palm','short','staccato')
    strength = np.clip((e.velocity + feel*rng.normal(0, 3.4))/110,.13,1.13)
    layer = int(np.clip(round(3.5*strength + (.25 if muted else 0)),1,4))
    cents = (-2.2 if hand==0 else 2.4) + feel*rng.uniform(-2.6,2.6)
    x,_ = bank.play('pickup',e.key,hold+.36,layer,rr,cents/100)
    wave=x[:,0]
    # Align level to the body, keeping a real pick's crest and the recording's decay.
    power=np.sqrt(np.mean(wave[:min(len(wave),4400)]**2))
    wave=wave*(.091*strength**1.34/max(.019,power))
    t=np.arange(len(wave),dtype='f')/SR
    if muted:
        pressure = rng.uniform(.88,1.14)
        wave = .58*wave+.42*band(wave,47,1640,2)
        wave *= np.exp(-t*pressure*(19 if e.style=='mute' else 12))
        wave *= smooth((hold+.038-t)/.066)
        # The muted samples are dead-string transients, never pitched replacements.
        string = int(np.clip(6-round((e.key-39)/5),1,6))
        dry,_=bank.play('mute',string,.16,rr=rr)
        m=min(len(wave),len(dry))
        wave[:m]+=dry[:m,0]*np.exp(-t[:m]*39)*strength*.15
    else:
        tail=.205 if tone=='clean' else .115
        wave*=smooth((hold+tail-t)/tail)
    wave*=smooth(t/.0011)*smooth((t[-1]-t)/.016)
    return wave


def _amp(x,hand,tone):
    clean=tone=='clean'
    pre,drive,mix,top={'clean':(1.9,1.35,.48,7400),'crunch':(4.6,2.4,.86,5780),
                       'drive':(8.45,3.9,.96,5260)}[tone]
    # Filter the bottom before clipping so a power chord retains its third string.
    y=body(band(x,61 if clean else 78,10500),[(156,141,-2),(672,600,1.35),(1440,1160,2.4)])
    dst=np.empty_like(y)
    for i in range(0,len(x),4*SR):
        a,b=max(0,i-180),min(len(x),i+4*SR)
        part=y[a:b+180]
        if not part.any():
            dst[i:b]=0
            continue
        u=signal.resample_poly(part,3,1)
        v=np.tanh(u*pre*(1+.038*hand)+.09)-math.tanh(.09)
        driven=np.tanh(v*drive)
        dst[i:b]=signal.resample_poly(driven,1,3)[i-a:b-a]
    dry=body(y,[(2700,2100,-1.2)])
    z=band(mix*dst+(1-mix)*dry*2,68,top+275*hand,4)
    z=body(z,[(119+hand*8,91,3.2),(311,204,-2.3),(695,415,-1.2),
              (1620+hand*150,940,1.9),(2610+hand*240,610,1.05),
              (3630,850,-3.65),(4730,970,-3.9),(6100,1250,-6.3)])
    return z


def _stack(x, hand, lead=False):
    # Push the pick into the gain stage. Restore the bottom after distortion,
    # so the low strings don't make the high strings disappear.
    cut = 115 if lead else 93
    x = band(x,cut,11300,2)
    x = body(x,[(162,190,-4.8),(495,325,-2.2),(1570,1400,3.1),(3280,2900,6.4)])
    dst = np.zeros_like(x)
    for i in range(0,len(x),4*SR):
        a,b = max(0,i-1000),min(len(x),i+4*SR)
        block = x[a:b+1000]
        if not block.any():
            continue
        u = signal.resample_poly(block,4,1)
        v = np.tanh(u*(5 if lead else 9)+.095)-math.tanh(.095)
        # A coupling capacitor before the second stage, with a small dry path.
        v = signal.lfilter([1,-1],[1,-.9945],v).astype('f')
        w = np.tanh(v * (3.55 if lead else 4.45) + u*2.1)
        y = np.tanh(w*(1.75+hand*.11)+v*.4)*.91+v*.12
        dst[i:b] = signal.resample_poly(y,1,4)[i-a:b-a]
    # Approximate two off-axis speaker positions and a short room. Reflections
    # stay on their own side of the pair, while the bass stays in phase.
    air = dst.copy()
    for ms,gain in ((.31,.125),(.79,-.147),(1.84,.11),(5.33,-.076),(11.6,.055),(19.1,-.044)):
        lag=round(ms*SR/1000*(1+hand*.24))
        air[lag:]+=dst[:-lag]*gain
    y = band(air,81 if not lead else 153,6500+hand*175,4)
    y = body(y,[(116+hand*5,83,4.2),(201,95,1.65),(290,106,-1.35),(458,380,-4.25),
                (687,470,-3.6),(911,146,-1.55),(1190,550,-2.55),(1610+hand*120,460,1.85),
                (1950+hand*95,315,-2.65),(2360+hand*170,596,2.75),(3090,330,-1.7),
                (3624+hand*124,715,2.65),(4045,310,-2.5),(4560+hand*233,440,1.37),
                (5430,970,-4.3),(6580,1520,-6.0)])
    if lead:
        y=body(y,[(635,520,1.8),(2150,970,1.65),(4830,2400,-3.8)])
    return y


def electric(bank,notes,count,step,seed,feel,tone):
    out=np.zeros((count,2),dtype='f')
    for hand in (0,1):
        rng=np.random.default_rng(seed+hand*1927)
        later={}
        duration=[]
        for e in reversed(notes):
            gap=(later.get(e.key,1e6)-e.beat)*step
            duration.append(max(.035,min(gap-.026,step*e.length)))
            later[e.key]=e.beat
        stroke=-1
        origin=-10
        for e,hold in zip(notes,reversed(duration)):
            if (e.beat-origin)*step>.035:
                stroke+=1
                origin=e.beat
                timing=feel*(hand*.010+rng.normal(0,.0027)+math.sin(origin*.57)*.003)
            # Different round robins per hand, including repeated notes on the same fret.
            rr=(stroke+hand*2+e.key)%4+1
            start=e.beat*step + timing + rng.normal(0,.0011)*feel
            wave=_pick(bank,e,hand,tone,rr,rng,feel,hold)
            _place(out[:,hand],start,wave)
            if e.style not in ('palm','mute') and hold>.12:
                noise,_=bank.play('release',e.key,.145,rr=rr)
                z=noise[:,0]
                envelope=np.arange(len(z))/SR
                _place(out[:,hand],start+hold,z*.14*smooth(envelope/.002)*smooth((envelope[-1]-envelope)/.026))
        out[:,hand]=_stack(out[:,hand],hand) if tone=='stack' else _amp(out[:,hand],hand,tone)
    out=.9*out+.1*out[:,::-1]
    out=compressor(out,-9 if tone=='clean' else -5,1.75,.018,.093)
    # Fixed calibration preserves the velocity curve across passages and stems.
    return out*{'clean':.544,'crunch':.223,'drive':.155,'stack':.176}[tone]

def melodic_lead(bank, events, count, step, seed, feel, stacked=False):
    """One centre guitar with a moving fretting hand and two quiet, filtered returns."""
    rng = np.random.default_rng(seed)
    x = np.zeros(count, dtype='f')
    previous = None
    for i,e in enumerate(events):
        hold = e.length * step
        start = e.beat * step + .012 + rng.normal(0,.0038)*feel
        wave = _pick(bank,e,0,'crunch',1+i%4,rng,feel,hold)
        t = np.arange(len(wave))/SR
        pitch = .025*np.exp(-30*t)
        if previous and e.style=='slide' and (e.beat-previous.beat-previous.length)*step<.085:
            pitch += .38*(previous.key-e.key)*np.exp(-t/.029)
        width = .12*feel*smooth((t-.15)/.28)*smooth((hold-t)/.08)
        pitch += width*np.sin(2*np.pi*(rng.uniform(4.6,5.6)*t+.11*t*t))
        source = np.cumsum(2**(pitch/12))-1
        bent = np.interp(source,np.arange(len(wave)),wave,right=0).astype('f')
        _place(x,start,bent)
        previous = e
    y = _stack(x,0,lead=True) if stacked else _amp(x,0,'crunch')
    y = body(band(y,165,6200),[(940,690,1.25),(2950,1580,-2.5)])
    out = np.column_stack((y*.94,y))
    echo = band(y,350,3550)
    for beats, hand, gain in [(.75,0,.205),(1,1,.158),(1.5,1,.078),(2.25,0,.042)]:
        _place(out[:,hand],step*beats,echo*gain)
    return compressor(out,-8,2,.012,.165)*(.093 if stacked else .106)
