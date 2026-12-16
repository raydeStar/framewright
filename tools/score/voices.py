"""CPU instruments for written notes. No sound bank, networking or ML runtime."""
import math

import numpy as np
from scipy import signal as dsp

SR = 48000
TAU = 2 * math.pi


def hz(note):
    return 440 * 2 ** ((note - 69) / 12)


def ramp(x):
    return np.clip(x, 0, 1)


def smooth(x):
    u = ramp(x)
    return u * u * (3 - 2 * u)


def noise(rng, count):
    return rng.standard_normal(count, dtype=np.float32)


def band(x, lo, hi, order=2):
    return dsp.sosfilt(dsp.butter(order, [lo, hi], fs=SR, btype="bandpass", output="sos"), x).astype('f')


def peak(x, freq, width, gain):
    """Resonating plates and cabinet EQ, bandwidth specified in Hz."""
    amp = 10 ** (gain / 40)
    w = TAU * freq / SR
    a = math.sin(w) * width / (2 * freq)
    c = -2 * math.cos(w)
    return dsp.lfilter([1 + a * amp, c, 1 - a * amp],
                       [1 + a / amp, c, 1 - a / amp], x).astype('f')


def body(x, modes):
    for mode in modes:
        x = peak(x, *mode)
    return x


def _decays(frames, modes):
    """Parallel damped sinusoids as complex rotors. Avoid a partial-by-sample matrix."""
    audio = np.zeros(frames, dtype='f')
    # Blocks with double-precision phase anchors prevent long bass tails going sharp.
    for freq, level, rate, phase in modes:
        if freq > 16500 or abs(level) < .001:
            continue
        length = min(frames, int(SR * 7.5 / rate))
        t = np.arange(length, dtype=np.float64) / SR
        audio[:length] += level * np.sin(TAU * freq * t + phase) * np.exp(-rate * t)
    return audio


def piano(note, hold, velocity, rng, *, pedal=0.5, **_):
    """Struck unisons, wound bass strings, hammer position, and staggered dampers."""
    register = float(ramp((note - 32) / 56))
    f = hz(note) * 2 ** ((note - 60) ** 3 * .00013 / 1200)
    # Stiffness increases at both ends of the scale, fastest in the treble.
    stiff = .000082 + .00052 * register**5 + .00011 * (1 - register)**4
    t60 = 10.5 - 7.2 * register
    release = min(2.8, .27 + 1.9 * pedal + max(0, note - 73) * .052)
    count = round((hold + release) * SR)
    t = np.arange(count, dtype='f') / SR
    modes = []
    strings = [0.] if note < 32 else [-.62, .55] if note < 46 else [-1.05, .18, 1.29]
    strike = .13 + .003 * rng.normal()
    for k in range(1, min(63, int(14700 / f) + 1)):
        # Velocity changes the excitation spectrum, not merely the fader.
        partial = f * k * math.sqrt((1 + stiff * k*k) / (1 + stiff))
        pressure = math.sin(math.pi * strike * k) / .397
        rolloff = math.exp(-(partial / (1550 + velocity**1.8 * 8200)) ** 1.1)
        gain = pressure * rolloff / k ** (1.39 - .29 * velocity)
        if note < 52 and k == 1:
            gain *= .52 + note / 118
        rate = (6.91 / t60) * (1 + .14 * k + .0026 * k*k)
        phase = rng.normal(0, .14)
        for i, cents in enumerate(strings):
            offset = cents * (.74 + register * .52) + rng.normal(0, .06)
            modes.append((partial * 2**(offset / 1200), gain / len(strings),
                          rate * (.84 + i * .19), phase + rng.normal(0, .07)))
        # A fast transverse component dies away before the coupled string tail.
        modes.append((partial * 1.00025, gain * (.44 + velocity * .38), rate * 4 + 4, phase))
    y = _decays(count, modes)
    contact = .0038 + .006 * (1 - velocity) + .002 * (1 - register)
    y *= 1 - np.exp(-t / contact)
    y *= np.exp(-np.maximum(0, t - hold) * (6.6 / release))
    n = noise(rng, count)
    y += (.055 + .11 * velocity) * band(n, 520, 1900 + 4000*velocity) * np.exp(-t * 74)
    y += .18 * band(n, 70, 340) * np.exp(-t * 47)
    y += .011 * band(n, 150, 1500) * np.exp(-np.abs(t - hold) * 97) * (1 - pedal)
    return y * smooth(t/.0013) * smooth((t[-1]-t)/.03) * (.15 + .85 * velocity**1.65)


def drift(t, rng, period):
    times = np.arange(0, float(t[-1])+period*2, period)
    return np.interp(t, times, rng.normal(0, 1, len(times))).astype('f')


def cello(note, hold, velocity, rng, *, articulation="arco", previous=None, **_):
    """Stick/slip excitation with correlated pressure, delayed vibrato and bow noise."""
    if articulation in ("pizz", "pizzicato"):
        return pluck(note, hold, velocity, rng, articulation="mute") * .8
    joined = previous is not None and articulation in ("legato", "slide")
    short = articulation in ("short", "staccato", "spiccato")
    release = .095 if joined or short else .265
    attack = min(hold * .4, .028 if joined or short else .054 + .055*(1-velocity))
    t = np.arange(round((hold + release)*SR), dtype='f') / SR
    pressure = (.78 + .21 * np.sin(np.pi * ramp(t/hold)) + .036 * drift(t,rng,.155))
    rate = rng.uniform(4.55, 5.65) + drift(t,rng,.32)*.14
    vibrato = np.sin(TAU / SR * np.cumsum(rate,dtype=np.float64) + rng.uniform(0, TAU))
    cents = vibrato * (7 + velocity * 13) * smooth((t - attack)/.26) * pressure
    cents += drift(t,rng,.048)*1.9 + drift(t,rng,.27)*2.6
    if joined:
        glide = .122 if articulation == "slide" else .048
        cents += np.clip(previous-note,-5,5) * 100 * (1-smooth(t/min(glide,hold*.45)))
    else:
        cents -= (4 + rng.random()*9) * np.exp(-t*33)
    phase = np.cumsum(hz(note)*np.exp2(cents/1200)/SR) + rng.random()
    # Band-limited bowed pulse with a moving contact point. Sample the table
    # continuously so the oscillation follows small pitch changes without steps.
    def wave(contact, slope):
        partials = np.zeros(2049,complex)
        k = np.arange(1, min(140, round(14100/hz(note))))
        partials[k] = np.exp(-.07j*k) * (1 - .5 * np.cos(TAU*k*contact)) / k**slope
        table = np.fft.irfft(partials * 2048)
        return np.interp(phase % 1 * 4096, np.arange(4097), np.r_[table,table[0]]).astype('f')
    grit = ramp((pressure-.6) * velocity * 2.4 + .26*np.exp(-t*23))
    y = wave(.116,1.34) * (1-grit) + wave(.078,.93) * grit
    rasp = band(noise(rng,len(t)), 820, 7900)
    y += rasp * (.023 + .082*np.exp(-t * 25) + .012*grit)
    amp = smooth(t/attack) * pressure * (.2 + .8 * velocity)
    amp *= smooth((t[-1]-t)/release) * np.exp(-np.maximum(t-hold,0)*6)
    if short:
        amp *= np.exp(-t*6.4)
    return y * amp


def pluck(note, hold, velocity, rng, *, articulation="pick", **_):
    """Variable pick position, ringing strings and palm contact, before the amp."""
    mute = articulation in ("mute","palm")
    f = hz(note) * 2**(rng.normal(0,1.6)/1200)
    t = np.arange(round((hold + (.075 if mute else .23)) * SR), dtype='f')/SR
    pick = rng.uniform(.134,.209)
    modes = []
    for k in range(1, min(75, int(11800/f)+1)):
        amp = (math.sin(k*pick*math.pi)*math.sin(k*.116*math.pi)*4 /
               (k**(1.39 if mute else 1.24)))
        decay = (9.7 if mute else 1.26) + k * (.76 if mute else .21) + .007*k*k
        modes.append((k*f*math.sqrt(1+.000013*k*k),amp,decay,rng.normal(0,.035)))
    y = _decays(len(t), modes)
    y += band(noise(rng,len(t)),1200,6600) * (.11 + .14*velocity)*np.exp(-t*104)
    y *= smooth(t/.0013) * np.exp(-np.maximum(0,t-hold)*38) * smooth((t[-1]-t)/.03)
    return y * velocity**1.25


def resonate(x, instrument):
    if instrument == "piano":
        return body(band(x, 38, 14800), [(134,73,1.6),(269,105,-2.2),(690,510,1),(2680,1320,1.5)])
    if instrument == "cello":
        return body(band(x, 54, 8300), [(101,36,4.1),(173,52,3.5),(247,65,3.0),(350,99,-2),
              (490,86,2.6),(710,212,-2),(1050,500,1.2),(2200,1020,2.8),(3400,650,-3)])
    return x
