"""A stereo room, stereo-linked dynamics and loudness measurements at 48 kHz."""
import math
import numpy as np
from scipy import signal as dsp
from voices import SR, band, noise, peak, smooth


def db(value):
    return 20 * math.log10(max(1.e-12, float(value)))


def compressor(audio, threshold, ratio, attack=.025, release=.18):
    """Linked feed-forward gain at 1 ms intervals. Never pump the stereo image."""
    padded = np.pad(audio, ((0, (-len(audio)) % 48), (0, 0)))
    power = np.mean(padded.reshape(-1, 96)**2, axis=1)
    excess = 10*np.log10(np.maximum(power, 1e-16)) - threshold
    target = (1/ratio - 1) * np.where(excess > 3, excess, np.maximum(excess+3, 0)**2/12)
    ga, gr = math.exp(-.001/attack), math.exp(-.001/release)
    gains = np.empty(len(target))
    last = 0.
    for j, point in enumerate(target):
        pole = ga if point < last else gr
        last = last * pole + (1-pole)*point
        gains[j] = 10**(last/20)
    # Linear interpolation prevents audible steps on sustained low notes.
    curve = np.empty(len(audio),dtype='f')
    for j in range(0,len(audio),SR*10):
        idx = np.arange(j,min(j+SR*10,len(audio)))
        curve[j:j+len(idx)] = np.interp(idx/48, np.arange(len(gains)), gains)
    return audio*curve[:,None]


def room(x, seed, seconds=1.68):
    """One shared, early-reflection stereo space with a darker diffuse tail."""
    result = np.empty((len(x),2),dtype='f')
    rng = np.random.default_rng(seed)
    t = np.arange(int(SR*seconds),dtype='f')/SR
    for ch in range(2):
        early = np.zeros(len(t),dtype='f')
        for delay,amplitude in zip([.019,.026,.033,.041,.053,.068,.078],[.48,.37,-.32,.26,-.23,.14,.1]):
            early[int(SR*(delay+rng.uniform(-.0029,.0029)))] = amplitude
        tail = (band(noise(rng,len(t)),190,7400)*np.exp(-9*t/seconds)
                + band(noise(rng,len(t)),170,2600)*np.exp(-6.5*t/seconds)*1.4)
        tail *= smooth((t-.03)/.05) * smooth((t[-1]-t)/.06)
        ir = band(early,155,8300) + tail*(.68/np.linalg.norm(tail))
        result[:,ch] = dsp.oaconvolve(x, ir)[:len(x)]
    return result


def finalize(dry, send, seed, space, glue):
    wet = room(send,seed)
    y = dry + wet*space
    for ch in range(2):
        y[:,ch] = peak(band(y[:,ch],26,20000),290,265,-.65)
    if glue:
        y = compressor(y,-17,1.48)
    y *= smooth(np.minimum(1,np.arange(len(y),0,-1,dtype='f')/(.11*SR)))[:,None]
    return y


def meter(x):
    """K weighting, 400 ms blocks, 75% overlap, absolute and relative gates.
    Stereo only. Measure intersample peaks by 4x oversampling with overlap."""
    energy = np.zeros(len(x),dtype='f')
    for ch in range(2):
        u = dsp.lfilter([1.53512485958697,-2.69169618940638,1.19839281085285],
                        [1,-1.69065929318241,.73248077421585],x[:,ch])
        u = dsp.lfilter([1,-2,1],[1,-1.99004745483398,.99007225036621],u)
        energy += u*u
    n = SR//10
    blocks = energy[:len(x)//n*n].reshape(-1,n).mean(axis=1,dtype='d')
    if len(blocks)<4:
        raise ValueError('A listening pass must contain at least 400 ms.')
    powers = np.convolve(blocks,np.full(4,.25),mode='valid')
    powers = powers[powers>10**((-70+.691)/10)]
    if not len(powers):
        raise ValueError('The selected passage is silent.')
    gated = powers[powers > powers.mean()/10]
    peak_value = 0.
    for j in range(0,len(x),5*SR):
        a,b = max(j-128,0),min(j+5*SR+128,len(x))
        pcm = dsp.resample_poly(x[a:b],4,1,axis=0,window=('kaiser',9.0))
        peak_value = max(peak_value, float(np.abs(pcm[(j-a)*4:(j+5*SR-a)*4]).max()))
    return {'lufs': float(-.691+10*np.log10(gated.mean())), 'truePeakDb':db(peak_value)}


def match(tracks, target=-18., ceiling=-1.6):
    """Pick one safe listening level for the entire set. Never limit a reference."""
    measured = [meter(t) for t in tracks]
    level = min([float(target)] + [m['lufs'] + ceiling - m['truePeakDb'] for m in measured])
    for track, m in zip(tracks,measured):
        gain = level-m['lufs']
        yield track * 10**(gain/20), {**m,'trimDb':gain,'outputLufs':level,
                                      'outputTruePeakDb':m['truePeakDb']+gain}
