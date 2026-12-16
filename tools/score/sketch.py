"""A rough harmonic starting point from local audio. No source separation or voice synthesis."""
import math
import numpy as np
import soundfile as sf
from scipy import signal

PITCHES = 'C C# D Eb E F F# G Ab A Bb B'.split()


def _tempo(energy):
    # Work on spectral changes so sustained notes do not vote for arbitrary beats.
    onset = np.maximum(np.diff(energy,axis=0),0).sum(axis=1)
    onset -= np.mean(onset)
    if len(onset)<180 or np.max(onset)<1e-6:
        return 120
    corr=signal.correlate(onset,onset,'full',method='fft')[len(onset)-1:]
    bpms=np.arange(68,181)
    lag=3000/bpms
    score=np.interp(lag,np.arange(len(corr)),corr)+.35*np.interp(2*lag,np.arange(len(corr)),corr)
    return int(bpms[np.argmax(score*np.exp(-.27*np.log2(bpms/115)**2))])


def sketch(path,tempo=None,meter='4/4'):
    if meter not in ('4/4','3/4','6/8') or tempo is not None and (type(tempo)!=int or not 30<=tempo<=300):
        raise ValueError('Use 4/4, 3/4 or 6/8 and a tempo between 30 and 300.')
    with sf.SoundFile(path) as f:
        sr=f.samplerate
        if f.channels not in (1,2) or sr not in (32000,44100,48000,88200,96000) or not 1<=len(f)/sr<=360:
            raise ValueError('Choose one second to six minutes of mono or stereo music.')
        x=f.read(dtype='float32',always_2d=True).mean(1)
    if not np.isfinite(x).all() or np.max(abs(x))<1.e-5:
        raise ValueError('No usable signal was found in this audio.')
    rate=12000
    x=signal.resample_poly(x,rate,sr)
    frames=np.lib.stride_tricks.sliding_window_view(np.pad(x,2048),4096)[::240]
    window=signal.windows.hann(4096).astype('f')
    bins=np.arange(20,420)
    keys=np.rint(69+12*np.log2((bins*rate/4096)/440)).astype(int)
    pitch=np.eye(12,dtype='f')[keys%12]
    # Keep the spectral workspace small even at the six-minute boundary.
    spectra=[]
    for start in range(0,len(frames),384):
        fft=np.fft.rfft(frames[start:start+384]*window,axis=1)
        spectra.append(np.log1p(abs(fft[:,bins])).astype('f'))
    energy=np.concatenate(spectra)
    bpm=tempo or _tempo(energy)
    beats=4 if meter=='4/4' else 3
    span=beats*60/bpm
    bars=min(int(360/span),max(1,round(len(x)/rate/span)))
    profiles=np.maximum(energy-energy.mean(axis=1,keepdims=True),0)**2 @ pitch
    templates=[]
    names=[]
    for n,name in enumerate(PITCHES):
        for offset,suffix in ((4,''),(3,'m')):
            row=np.zeros(12)
            row[[n,(n+offset)%12,(n+7)%12]]=[1,.76,.83]
            templates.append(row)
            names.append(name+suffix)
    strength = profiles @ np.array(templates).T
    result=[]
    for i in range(bars):
        rows=strength[round(i*span*50):round((i+1)*span*50)]
        result.append(names[int(rows.mean(0).argmax())] if rows.size and rows.max() else (result[-1] if result else 'C'))
    width=max(8,math.ceil(bars/32))
    sections=[]
    for start in range(0,bars,width):
        part=result[start:start+width]
        sections.append(dict(id='guide'+str(start),type='duet' if not start and bars>width else 'rock',
                             chords=part,bars=len(part),melody='',lyrics=''))
    return dict(tempo=bpm,meter=meter,key=names[int(strength.mean(0).argmax())],sections=sections)
