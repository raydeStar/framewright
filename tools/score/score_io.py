"""A portable multitrack SMF plus an ABC lead sheet for Framewright's music editor."""
import struct
from performance import check_score

PPQ = 480
PROGRAMS = {'piano':(0,0),'cello':(1,42),'guitar':(2,29),'bass':(3,33),'drums':(9,0)}


def _vlq(n):
    result = [n & 127]
    n >>= 7
    while n:
        result.insert(0,(n&127)|128)
        n >>= 7
    return bytes(result)


def _text(s, meta):
    b = s.encode('utf-8')[:240]
    return bytes([255,meta])+_vlq(len(b))+b


def _track(events,stop):
    buf = bytearray()
    tick = 0
    for at,_,data in sorted(events,key=lambda e:(e[0],e[1])):
        buf.extend(_vlq(at-tick))
        buf.extend(data)
        tick = at
    buf.extend(_vlq(max(stop-tick,0))+b'\xff\x2f\0')
    return b'MTrk'+struct.pack('>I',len(buf))+buf


def midi(score, realized=None):
    from orchestration import PROGRAMS as extra
    parts = check_score(score) if realized is None else realized
    top,bottom = map(int,score.get('meter','4/4').split('/'))
    tempo = round(60_000_000/score['tempo'])
    stop = round(score['beats']*PPQ)
    conductor = [(0,0,b'\xff\x51\x03'+tempo.to_bytes(3,'big')),
                 (0,1,bytes([255,88,4,top,bottom.bit_length()-1,24,8]))]
    for m in score.get('sections',[]):
        conductor.append((round(m['beat']*PPQ),2,_text(m['name'],6)))
    output = [_track(conductor,stop)]
    for name, rows in parts.items():
        ch,pgm = (PROGRAMS | extra)[name]
        events = [(0,-2,_text(name,3)),(0,-1,bytes([192+ch,pgm]))]
        # Avoid an overlapping note-off killing a new attack on the same key.
        next_on = {}
        for e in reversed(rows):
            at = min(stop-1,round(e.beat*PPQ))
            off = min(next_on.get(e.key,stop),round((e.beat+e.length)*PPQ))
            if off>at:
                events.append((at,1,bytes([144+ch,e.key,e.velocity])))
                events.append((off,0,bytes([128+ch,e.key,0])))
                next_on[e.key] = at
        output.append(_track(events,stop))
    return b'MThd'+struct.pack('>IHHH',6,1,len(output),PPQ)+b''.join(output)


def abc(score, doc):
    """Project the highest piano voice onto a sixteenth grid. MIDI is full resolution."""
    parts = check_score(score)
    numerator,denominator = map(int,doc['meter'].split('/'))
    bar = round(numerator*16/denominator)
    ticks = round(score['beats']*4)
    lead = [None]*ticks
    for e in parts.get('piano',parts.get('cello',[])):
        start = round(e.beat*4)
        for t in range(start,min(ticks,max(start+1,round((e.beat+e.length)*4)))):
            lead[t] = max(e.key,lead[t] or 0)
    names = ['=C','^C','=D','_E','=E','=F','^F','=G','^G','=A','_B','=B']
    def symbol(n):
        if n is None:
            return 'z'
        octaves = n//12-5
        return names[n%12]+("'"*octaves if octaves>=0 else ','*(-octaves))
    chords = [s['chords'][i%len(s['chords'])] for s in doc['sections'] for i in range(s['bars'])]
    bars = []
    for t in range(0,ticks,bar):
        chunk = lead[t:t+bar]
        seq = []
        i = 0
        while i<len(chunk):
            j = i+1
            while j<len(chunk) and chunk[j]==chunk[i]:
                j+=1
            seq.append(symbol(chunk[i])+str(j-i))
            i = j
        bars.append('"'+chords[(t//bar)%len(chords)]+'"'+' '.join(seq))
    key = doc['key'].replace(' minor','m').replace(' major','')
    head = ['X:1','T:'+doc['title'].replace('\n',' ').replace('\r',' '),'M:'+doc['meter'],
            'L:1/16',f"Q:1/4={score['tempo']}",'K:'+key,'V:Vocal','V:Ins']
    return '\n'.join(head+['[V:Vocal] '+' | '.join(['z'+str(bar)]*len(bars))+' |]',
                           '[V:Ins] '+' | '.join(bars)+' |]'])+'\n'
