"""Write editable instrumental parts from a progression and a compact lead sheet."""
import re
from performance import INSTRUMENTS, check_score

NATURALS = dict(C=0,D=2,E=4,F=5,G=7,A=9,B=11)
INTERVALS = {'':(0,4,7), 'm':(0,3,7), '7':(0,4,7,10), 'maj7':(0,4,7,11),
             'm7':(0,3,7,10), 'dim':(0,3,6), 'aug':(0,4,8), 'sus2':(0,2,7),
             'sus4':(0,5,7), '6':(0,4,7,9), 'm6':(0,3,7,9), 'dim7':(0,3,6,9),
             'm7b5':(0,3,6,10), '7sus4':(0,5,7,10), 'm(maj7)':(0,3,7,11)}


def pitch(letters):
    return (NATURALS[letters[0]] + letters.count('#') - letters.count('b')) % 12


def chord(symbol):
    found = re.fullmatch(r'([A-G][#b]?)([^/]*)(?:/([A-G][#b]?))?',symbol)
    if not found or found[2] not in INTERVALS:
        raise ValueError('Unsupported chord. Use a standard chord symbol, for example Dm, F or A7.')
    root = pitch(found[1])
    return root, INTERVALS[found[2]], pitch(found[3] or found[1])


def melody(text):
    """Scientific note names, optional quarter-note lengths after /, and rests."""
    if not text.strip():
        return []
    out = []
    for t in text.replace('|',' ').split():
        note = re.fullmatch(r'(?:([A-G][#b]?)([1-7])|(R|-))(?:/(\d{1,2}(?:\.\d{1,3})?))?',t)
        if not note or not .0625<=float(note[4] or 1)<=16:
            raise ValueError('Use pitches like D5 A4/0.5 F5/2 or R for a rest.')
        out.append((None if note[3] else 12*(1+int(note[2]))+pitch(note[1]),float(note[4] or 1)))
    return out


def arrange(doc):
    tempo = doc['tempo']
    num,den = map(int,doc['meter'].split('/'))
    measure = num*4/den
    if not .5<=measure<=16 or not 30<=tempo<=300:
        raise ValueError('Use 30 to 300 BPM and bars between 0.5 and 16 quarter notes.')
    output = {name:[] for name in INSTRUMENTS}
    when = 0.
    markers = []
    last = 52
    for section in doc['sections']:
        symbols = section['chords']
        bars = section['bars']
        if not symbols or not 1<=bars<=128 or (when+bars*measure)*60/tempo>360:
            raise ValueError('Supply a chord progression and keep the piece within six minutes.')
        feel = section['type'].lower()
        full = feel in ('rock','chorus','finale','heavy','band')
        build = feel in ('build','lift','verse')
        markers.append({'beat':when,'name':section['type'],'bars':bars,'chords':symbols})
        tune = melody(section.get('melody',''))
        if tune:
            loc = 0.
            i = 0
            while loc < measure*bars-1e-6:
                key,length = tune[i%len(tune)]
                if key:
                    output['piano'].append([when+loc,key,min(length,measure*bars-loc)*.92,
                                            79 if loc%measure==0 else 68,'pedal'])
                loc += length
                i += 1
        for bar in range(bars):
            root,intervals,low = chord(symbols[bar%len(symbols)])
            bass = 28 + (low-4)%12
            tones = [48 + root+j for j in intervals]
            def put(part,at,key,length,velocity,art='normal'):
                if at < measure-1.e-5:
                    output[part].append([round(when+at,5),key,round(length,5),velocity,art])
            if not tune:
                pattern = (2,1,0,1) if bar%2 else (0,2,1,2)
                for i,j in enumerate(pattern):
                    put('piano',i*measure/4,tones[j]+(12 if root<=7 else 0),measure*.24,
                        (77,59,69,54)[i],'pedal')
            put('piano',0,bass,measure*.81,51 if not full else 66,'pedal')
            for i,j in enumerate((0,2,1)):
                put('piano',(i+1)*measure/8,tones[j],measure*.33,[44,48,53][i],'pedal')
            # Move by small intervals between available chord tones.
            around = sorted(n for n in range(41,64) if (n-root)%12 in intervals)
            if feel not in ('piano','solo'):
                for i in range(2):
                    target = last + ((2 if bar%2 else -2) if i else 0)
                    last = min(around,key=lambda n:abs(n-target)+(1.3 if n==last else 0)+.14*abs(51-n))
                    put('cello',i*measure/2,last,measure*.49,(72 if full else 57)+i*5,
                        'arco' if i==0 and bar%2==0 else 'legato')
            if build or full:
                for i in range(8):
                    t = i*measure/8
                    if i in (0,3,4,6):
                        put('bass',t,bass,measure*(.29 if i in (0,4) else .11),84 if full else 61)
                    if full and i in (0,1,3,4,5,6):
                        for interval in ((0,7,12) if i in (0,4) else (0,7)):
                            g = 38+(root-2)%12
                            put('guitar',t+interval*.001,g+interval,measure*(.21 if i in (0,4) else .097),
                                101 if i in (0,4) else 78,'open' if i in (0,4) else 'palm')
                    if i in ((0,3,4,7) if full else (0,4)):
                        put('drums',t,36,.4,106 if full else 81)
                    if i in (2,6):
                        put('drums',t,38,.5,107 if full else 82)
                    elif i==5 and bar%2:
                        put('drums',t,38,.18,48,'ghost')
                    put('drums',t,46 if i==7 and full else 42,measure/8,64 if i%2 else 82)
                if full and bar%4==0:
                    put('drums',0,49,2,89)
                if bar==bars-1:
                    for i,key in enumerate([48,45,43]):
                        put('drums',measure*(.8125+i*.0625),key,.33,81+7*i)
            when += measure
    score = {'version':1,'tempo':tempo,'meter':doc['meter'],'beats':when,
             'tracks':{k:v for k,v in output.items() if v},'sections':markers}
    check_score(score)
    return score
