"""An opt-in band arrangement. Follow the existing guitar entrances, harmony and form."""
from bisect import bisect_left

from arrange import chord
from performance import Event


def heavy_melodic(score, parts):
    if not parts.get('guitar') or not score.get('sections'):
        raise ValueError('Heavy + melodic needs a guitar part and a chord chart.')
    top, bottom = map(int, score['meter'].split('/'))
    span = top * 4 / bottom
    step = 60 / score['tempo']
    entrances = [n.beat for n in parts['guitar']]
    keys = parts.get('piano', [])
    beats = [n.beat for n in keys]
    rhythm, lead = [], []
    last = None

    for section in score['sections']:
        form = section['name'].lower()
        lifting = form in ('chorus', 'finale', 'lift')
        chords = section['chords']
        for i in range(section['bars']):
            start = section['beat'] + span * i
            end = start + span
            first = bisect_left(entrances, start - .00001)
            if first == len(entrances) or entrances[first] >= end - .00001:
                last = None
                continue
            root, intervals, _ = chord(chords[i % len(chords)])
            fifth = intervals[2]
            low = 34 + (root - 10) % 12
            final = i + 1 == section['bars']
            # The numbers are sixteenths of a bar, so odd and compound meters
            # retain their own downbeats. Pull the pick back on the answering hits.
            if lifting:
                pattern = [(0, 10.9, 110), (11, 1, 77), (12, 3.6, 96)]
                if i % 4 == 2:
                    pattern = [(0, 5.6, 102), (6, 9.6, 111)]
                if final:
                    pattern = [(0, 15.2, 111)]
            elif form == 'heavy':
                pattern = [(0, 1.4, 115), (2, .95, 89), (3, .84, 69), (6, 1.6, 111),
                           (8, 3.7, 114), (12, 1, 97), (14, .85, 87)]
                if i % 2:
                    pattern = [(0, 2.8, 114), (4, .88, 87), (6, 1.45, 106), (9, .91, 86), (10, 4, 114)]
                if final:
                    pattern = [(0, 5, 114), (6, 1.2, 99), (8, 2.6, 106)]
            else:
                pattern = [(0, 3.55, 112), (4, 1.25, 79), (6, 1.42, 100),
                           (8, 3.5, 109), (12, 1.05, 86), (14, 1.22, 76)]
                if i % 2:
                    pattern = [(0, 1.55, 108), (3, .9, 80), (6, 5.6, 110), (12, 2.8, 97)]
                if i % 4 == 3:
                    pattern = [(0, 5.5, 110), (6, 1.4, 87), (8, 6.5, 106)]
            if span * step < .85:
                pattern = [(0, 6.8, 105), (8, 6.8 if lifting else 1.5, 92)]

            for pos, width, velocity in pattern:
                at = start + span * pos / 16
                muted = width < 2
                notes = [low, low + fifth] if muted else [low, low + fifth, low + 12]
                if muted and velocity < 90:
                    notes = [low]
                rake = min(.004 / step, span * width / 120)
                length = span * width / 16
                for j, pitch in enumerate(notes):
                    rhythm.append(Event(at + j*rake, pitch, length - j*rake, velocity - j*3,
                                        'palm' if muted else 'open'))

            # Answer an upper piano note in a different register. Let the breakdown
            # breathe. The last two bars bring the upper voice back before the cut.
            if form == 'heavy' and i < section['bars'] - 2:
                continue
            if not lifting and form != 'heavy' and i % 4 == 0 and not final and section['bars'] > 1:
                continue
            high = [n.key for n in keys[bisect_left(beats,start):bisect_left(beats,end)] if n.key >= 60]
            target = 68 if lifting else 63
            pool = [k for k in range(target-6, target+8) if (k-root) % 12 in intervals[:3]]
            # Pick a singable register, with a third in the chord to give the
            # two-note rhythm part a major or minor colour.
            def cost(k):
                return (abs(k-target)*.56 + abs(k-(last or target))*.76
                        + 2.9*(last == k) - 1.8*((k-root) % 12 == intervals[1])
                        - 2.8*bool(high and k % 12 == high[0] % 12))
            note = min(pool, key=cost)
            other = min((k for k in pool if k != note),
                        key=lambda k: abs(k-note) + (1.3 if (k>note) == (i%2 == 0) else 0))
            if final:
                line = [(0, note, 15.3, 95)]
            elif lifting and i % 4 in (0, 2):
                line = [(0, note, 9.85, 96), (10, other, 5.8, 86)]
            elif lifting:
                line = [(0, note, 15.6, 88)]
            elif i % 4 == 1:
                line = [(6, other, 3.7, 75), (10, note, 5.65, 84)]
            else:
                line = [(0 if i%2==0 else 4, note, 15.5 if i%2==0 else 10.4, 85)]
            for pos, pitch, width, vel in line:
                style = 'slide' if last and 1 <= abs(last-pitch) <= 5 else 'pick'
                lead.append(Event(start + span*pos/16, pitch, width*span/16, vel, style))
                last = pitch
    if not rhythm:
        raise ValueError('The guitar part does not overlap any written bars.')
    return rhythm, lead
