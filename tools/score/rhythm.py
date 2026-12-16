"""Picked strings, independent amplifier takes and a velocity-sensitive drum kit."""
import math

import numpy as np
from scipy import signal as dsp

from voices import SR, TAU, band, body, noise, pluck, smooth
from mix import compressor
from performance import pan_to


def drum(key, v, rng, style):
    kick = key in (35,36)
    snare = key in (37,38,39,40)
    tom = key in (41,43,45,47,48,50)
    hat = key in (42,44,46)
    length = .63 if kick else .52 if snare else .86 if tom else (.58 if key==46 else .19) if hat else 2.9
    t = np.arange(int(SR*length),dtype='f')/SR
    n = noise(rng,len(t))
    pitch = rng.uniform(.976,1.024)
    if kick:
        phase = TAU * pitch * (51*t + (2.32+.52*v)*(1-np.exp(-45*t)))
        thud = np.sin(phase)*np.exp(-14*t)
        beater = band(n,1250,5400)*np.exp(-t*280)*v
        y = 1.5*np.tanh(1.32*thud + beater*.65) + .16*np.sin(phase*1.98)*np.exp(-27*t)
        pan = 0
    elif snare or tom:
        base = 187 if snare else {41:88,43:105,45:124,47:142,48:169,50:196}[key]
        f = pitch*base*(.94+.09*v)
        phase = TAU*f*(t+.00275*(1-np.exp(-t*51)))
        shell = np.sin(phase) + .37*np.sin(1.593*phase) + .19*np.sin(2.142*phase)
        y = shell*np.exp(-t*(22 if snare else 10))*.91
        y += band(n,430,2900)*np.exp(-t*112)*1.14
        if snare:
            wires = band(n,1590,13700,1)*np.exp(-t*(15.5 - 4*v))
            y += (.58+.54*v)*wires + .38*band(n,630,4050)*np.exp(-34*t)
            if style=='rim' or key==37:
                y = .18*y + .8*np.sin(phase*4.36)*np.exp(-t*69)
        pan = -.085 if snare else (46-key)*.105
    else:
        # Inharmonic metal modes and filtered contact noise share an envelope.
        shell = np.zeros(len(t),dtype='f')
        for f in [3671,4363,5059,5933,6900,7843,9919,12121]:
            tone = f*rng.uniform(.988,1.012)
            shell += .053*np.sin(TAU*tone*t+rng.uniform(-3,3))*np.exp(-t*f/3000)
        hiss = band(n,5250 if hat else 3160,16700)
        decay = 49 if hat and key!=46 else 9 if hat else 2.35
        y = (.4*hiss+shell)*np.exp(-t*decay)
        y += .18*band(n,1950,12000)*np.exp(-t*154)
        pan = -.39 if hat else (.46 if key in (51,53,59) else -.56)
    return y*smooth(t/.00075)*smooth((t[-1]-t)/.045)*v**1.33,pan


def hit(out,pos,ev,name,hold,vel,rng,feeling):
    if name=='drums':
        y,pan = drum(ev.key,vel,rng,ev.style)
        if ev.key==46 and hold<len(y)/SR:
            y *= smooth((hold-np.arange(len(y))/SR)/.044)
        pan_to(out,pos,y,pan,.49 if ev.style=='ghost' else .85)
        return
    # Two actual performances before separate amplifiers. A delayed copy
    # would comb when summed to mono.
    for ch in range(2):
        late = round((.003 + feeling*(ch*.009+rng.uniform(-.002,.002))) * SR)
        y = pluck(ev.key,hold*(1+rng.normal(0,.008)),vel,rng,articulation=ev.style)
        start = pos+late
        count = min(len(y),len(out)-start)
        if count>0:
            out[start:start+count,ch] += y[:count]


def cabinet(x,ch):
    """Oversampled asymmetric drive and two mic positions on a damped cabinet."""
    y = band(x,81,7200)
    y = body(y,[(310,370,-2),(1050,770,3.6)])
    out = np.empty_like(x)
    for start in range(0,len(x),SR*4):
        first = max(0,start-120)
        last = min(len(x),start+4*SR)
        up = dsp.resample_poly(y[first:last+120],3,1)
        up = np.tanh(up*(3.3+.36*ch)+.13)-math.tanh(.13)
        up = np.tanh(1.81*up)
        out[start:last] = dsp.resample_poly(up,1,3)[start-first:last-first]
    y = band(out,84,5400+400*ch,3)
    return body(y,[(123+9*ch,81,3.6),(392,260,-2.8),(1550,1460,1.4),
                   (2450+240*ch,565,3.3),(3780,790,-3.3),(5090,1040,-4.2)])


def amplify(x,name):
    if name=='guitar':
        for ch in range(2):
            x[:,ch] = cabinet(x[:,ch],ch)
        return x*.65
    if name=='bass':
        mono = band(x[:,0],31,1450)
        mono = body(mono,[(82,68,2.4),(260,212,-2.6),(800,290,2.2)])
        x[:] = (.72*np.tanh(mono*1.64))[:,None]
        return x
    parallel = compressor(x,-23,4,attack=.009,release=.09)
    return .87*x + .38*parallel
