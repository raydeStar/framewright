"""Arrange supporting desks against a revision's harmony, meter and phrase boundaries."""
from arrange import chord
from performance import Event

PROGRAMS = {'violin':(4,40),'viola':(5,41),'contrabass':(6,43),'horn':(7,60),
            'flute':(8,73),'harp':(10,46),'percussion':(9,0),'lead':(11,30)}
FULL = {'rock','chorus','heavy','finale','band'}
BUILD = {'build','lift','verse'}


def orchestrate(score):
    top,bottom=map(int,score['meter'].split('/'))
    span=top*4/bottom
    voices={}
    previous={}
    def add(part,at,key,length,vel,style='arco'):
        if at<score['beats'] and length>0:
            voices.setdefault(part,[]).append(Event(round(at,6),key,round(length,6),vel,style))
    def lead(part,root,intervals,center,relative):
        pool=[n for n in range(center-6,center+8) if (n-root)%12 in intervals]
        last=previous.get(part,center)
        chosen=min(pool,key=lambda n:abs(n-last)*.75+abs(n-center)*.55+
                   (1.36 if n==last else 0)+(1.7 if n%12 in relative else 0))
        previous[part]=chosen
        return chosen
    for section in score['sections']:
        feel=section['name'].lower()
        full=feel in FULL
        build=feel in BUILD
        if feel in ('piano','solo'):
            continue
        bars=section['bars']
        chords=section['chords']
        for i in range(bars):
            b=section['beat']+i*span
            root,intervals,low=chord(chords[i%len(chords)])
            strength=85 if full else 62 if build else 43
            strength+=int(7*i/max(bars-1,1))-(4 if i%4==3 else 0)
            phrase='arco' if i%4==0 else 'legato'
            # Leave the entrance of an intimate duet for the principal players.
            if full or build or i>=min(4,bars//2):
                viola=lead('viola',root,intervals,61 if full else 59,[])
                add('viola',b,viola,span*.956,strength-6,phrase)
                violin=lead('violin',root,intervals,75 if full else 70,[viola%12])
                if full or i>0 or bars==1:
                    add('violin',b,violin,span*.97,strength,phrase)
            if full or build:
                add('contrabass',b,29+(low-5)%12,span*.9,strength-3,phrase)
                if full or i>=bars-2:
                    horn=lead('horn',root,intervals,55,[])
                    add('horn',b,horn,span*.90,strength-6,phrase)
                if i%4==0:
                    add('percussion',b,36,span*.8,strength+2,'accent')
                    add('percussion',b,49,span,strength-14,'normal')
                if i==bars-1 or i%4==3:
                    add('percussion',b+span*.75,40+(root-4)%12,span*.35,strength-5,'roll')
                if build or feel=='heavy':
                    for j in (0,3,6):
                        add('viola',b+span*j/8,48+root,span*.105,strength-13,'spiccato')
                if full and i%4 in (1,2):
                    answer=lead('flute',root,intervals,78,[violin%12])
                    add('flute',b+span*.25,answer,span*.65,strength-19,'legato')
            if i%4==3 or i==bars-1:
                for j,degree in enumerate([0,1,2,0]):
                    add('harp',b+span*(.5+.125*j),48+root+intervals[degree]+(12 if j==3 else 0),
                        span*.52,strength-8+j,'normal')
    for events in voices.values():
        events.sort(key=lambda n:n.beat)
    return voices
