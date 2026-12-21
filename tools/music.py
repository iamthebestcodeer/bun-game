#!/usr/bin/env python3
"""Plays the later climb's scores through FluidSynth. All notes below are written by hand.

    uv run --with pyfluidsynth --with numpy --with scipy python tools/music.py
Needs ffmpeg and the TimGM6mb soundfont (Debian package timgm6mb-soundfont).
"""
import subprocess, sys
from multiprocessing import Pool
from pathlib import Path
import fluidsynth as fs, numpy as np
from scipy.signal import butter, sosfilt

S = 44100
OUT = Path(__file__).resolve().parent.parent / 'assets'
CHORDS = {  # bass root, voicing
    'C': (36, [55, 60, 64, 67]), 'G': (43, [55, 59, 62, 67]), 'a': (33, [57, 60, 64, 69]), 'F': (41, [53, 57, 60, 65]),
    'd': (38, [53, 57, 62, 65]), 'e': (40, [52, 55, 59, 64]), 'E': (40, [52, 56, 59, 64]), 'f': (41, [53, 56, 60, 65]),
    'B': (34, [53, 58, 62, 65]), 'D': (38, [54, 57, 62, 66]), 'g': (43, [55, 58, 62, 67]), 'A': (33, [57, 61, 64, 69]),
}
# One bar per line: a chord, then eight eighth-notes. '+' holds, '-' rests.
SONGS = {
    'avalanche': dict(bpm=158, key=2, bank=[48, 9, 46, 38, 45, 11, 61, 14], pan=[52, 84, 30, 64, 44, 96, 72, 64], score='''
a 69 + 76 + 74 72 71 72
F 69 + + 72 77 + 76 72
C 67 + 76 + 74 72 74 76
G 74 + + 71 67 + 71 74
a 72 + 76 + 81 79 76 72
F 77 + + 76 72 + 69 72
d 74 + 77 + 76 74 72 74
E 71 + + + 68 71 74 76
F 77 + 76 77 81 + 77 76
G 79 + 77 79 83 + 79 77
a 81 + 79 76 72 + 76 79
e 76 + + 71 67 + 71 76
F 77 + 81 + 84 + 81 77
G 83 + 79 + 74 + 79 83
a 84 83 81 79 76 72 74 76
E 80 + + 76 71 + 74 71'''),
    'meltdown': dict(bpm=176, key=-1, bank=[81, 87, 30, 38, 29, 90, 62, 55], pan=[64, 50, 28, 64, 100, 84, 70, 64], score='''
a 69 - 69 72 - 69 74 72
a 69 - 69 72 76 74 72 69
F 65 - 69 72 - 69 77 76
G 74 - 71 74 79 77 74 71
a 81 + 79 76 - 72 74 76
a 81 + 84 81 79 76 72 74
d 77 - 74 77 81 77 74 69
E 76 74 71 68 71 74 76 80
F 81 + 77 72 - 72 77 81
G 83 + 79 74 - 74 79 83
e 79 + 76 71 67 71 76 79
a 81 79 76 72 69 72 76 81
d 86 + 84 81 77 81 77 74
f 80 + 77 72 68 72 77 80
E 83 80 76 71 76 80 83 88
E 88 + 86 83 80 76 74 71'''),
    'daybreak': dict(bpm=138, key=0, bank=[56, 73, 1, 33, 48, 46, 61, 52], pan=[60, 84, 44, 64, 90, 30, 74, 64], score='''
C 72 + 76 79 + 76 79 84
G 83 + 79 74 + 71 74 79
a 81 + 76 72 + 76 81 83
F 84 + 81 77 + + 76 77
C 79 + 76 72 + 74 76 79
G 74 + + 79 78 79 83 +
F 81 + 77 72 77 81 84 81
G 83 + + + 79 - 74 79
a 81 + 84 88 + 84 81 79
e 83 + 79 76 + 79 83 79
F 81 + 77 84 + 81 77 76
C 79 + + 76 72 + 76 79
d 77 + 81 86 + 84 81 77
f 80 + 84 + 80 77 72 +
C 79 84 88 + 86 84 83 84
G 86 + + + 83 79 74 71'''),
}

def render(name):
    song = SONGS[name]; bars = song['score'].split('\n')[1:]; beat = 60 / song['bpm']; rng = np.random.default_rng(12)
    synth = fs.Synth(gain=.42, samplerate=float(S)); font = synth.sfload('/usr/share/sounds/sf2/TimGM6mb.sf2')
    synth.set_reverb(roomsize=.45, damping=.45, width=1, level=.22)
    for ch, program in enumerate(song['bank']):
        synth.program_select(ch, font, 0, program); synth.cc(ch, 10, song['pan'][ch]); synth.cc(ch, 91, 8 if ch == 3 else 44)
    synth.program_select(9, font, 128, 0)
    events = []
    def note(b, ch, j, key, beats, vel):
        t = (b * 4 + j / 2) * beat; key = int(key) + (0 if ch == 9 else song['key'])
        events.append((t, 1, ch, key, int(np.clip(vel + rng.integers(-4, 5), 1, 126)))); events.append((t + beats * beat, 0, ch, key, 0))
    for b in range(32):
        chord, *line = bars[b % 16].split(); root, voicing = CHORDS[chord]; second = b >= 16; lift = 8 <= b % 16 < 16
        drum = lambda j, key, vel: note(b, 9, j, key, .2, vel)
        for j, key in enumerate(line):
            if key in '+-': continue
            hold = .42
            for later in line[j + 1:]:
                if later != '+': break
                hold += .5
            key = int(key); note(b, 0, j, key, hold, 98)
            under = max([x for v in voicing for x in (v, v + 12) if x <= key - 3], default=key - 12)
            if lift or second: note(b, 6, j, under, hold * .9, 60)                      # a second voice answers the tune
            if second and (j % 2 == 0 or name != 'daybreak'): note(b, 1, j, key + (12 if key < 76 else 0), hold * .8, 66)
        if name == 'avalanche':
            for j in range(16): note(b, 2, j / 2, voicing[(0, 1, 2, 3, 2, 1)[j % 6]] + 12, .3, 62 if j % 4 else 78)
            for j in range(8): note(b, 3, j, root + (12 if j in (3, 6) else 7 if j == 7 else 0), .4, 100)
            for j in (0, 3, 6): [note(b, 4, j, v, .3, 74) for v in voicing[:3]]
            for j in (0, 3, 4, 7) if second else (0, 4, 5): drum(j, 36, 116)
            for j in (2, 6): drum(j, 38, 110); drum(j, 39, 70)
            for j in range(16): drum(j / 2, 42 if j % 2 else 54, 60 + 26 * (j % 4 == 0))
            if b % 4 == 0: note(b, 7, 0, root + 24, 3, 84)
        elif name == 'meltdown':
            for j in range(16):
                note(b, 3, j / 2, root + (12 if j in (6, 14) else 0), .22, 108 if j % 4 == 0 else 88)
                drum(j / 2, 42, 88 if j % 2 == 0 else 58)
            for j in (0, 1.5, 3, 4, 5.5, 7):
                for k in (root + 12, root + 19): note(b, 2, j, k, .34, 74)
            if lift: [note(b, 4, 0, v, 3.7, 52) for v in (root + 24, root + 31)]
            for j in range(16): note(b, 5, j / 2, voicing[(0, 2, 1, 3)[j % 4]] + 12, .16, 50)
            for j in (0, .5, 3, 4, 4.5, 7, 7.5) if second else (0, 1.5, 3, 4, 5.5): drum(j, 36, 120)
            for j in (2, 6): drum(j, 38, 120); drum(j, 39, 86)
            if b % 8 == 0: note(b, 7, 0, root + 24, 1.5, 100)
        else:
            for j in range(16): note(b, 5, j / 2, (voicing + [voicing[0] + 12])[(0, 1, 2, 3, 4, 3, 2, 1)[j % 8]] + 12, .4, 56 if j % 4 else 70)
            for j in (0, 1.5, 3, 4, 6, 7): [note(b, 2, j, v, .4, 72) for v in voicing]
            for j in (0, 3, 4, 6): note(b, 3, j, root + (7 if j == 6 else 0), .8, 104)
            for v in voicing[1:]: note(b, 4, 0, v, 3.9, 58)
            if second: [note(b, 7, 0, v + 12, 3.9, 56) for v in voicing[1:3]]
            for j in (0, 2, 4, 6): drum(j, 36, 112)
            for j in (2, 6): drum(j, 38, 104); drum(j, 39, 84)
            for j in range(16): drum(j / 2, 46 if j % 4 == 2 else 42, 78 if j % 4 == 2 else 54)
        if b % 8 == 0: drum(0, 49, 96)
        if b % 8 == 7: [drum(5 + j / 2, k, 84 + j * 6) for j, k in enumerate((38, 38, 50, 48, 47, 45))]
        elif b % 4 == 3: [drum(6 + j / 2, k, 78 + j * 6) for j, k in enumerate((50, 48, 47, 43))]
    length = round(32 * 4 * beat * S); audio = np.zeros((length, 2)); at = 0
    # Everything still ringing at the end wraps to the start, so the loop has no seam.
    for t, on, ch, key, vel in sorted(events) + [(32 * 4 * beat + 2.5, 0, 0, 60, 0)]:
        end = round(t * S)
        if end > at:
            block = synth.get_samples(end - at).reshape(-1, 2) / 32768; idx = (at + np.arange(len(block))) % length
            audio[idx] += block; at = end
        synth.noteon(ch, key, vel) if on else synth.noteoff(ch, key)
    synth.delete()
    audio = sosfilt(butter(2, 38, 'high', fs=S, output='sos'), np.vstack([audio[-S:], audio]), axis=0)[S:]
    audio = .88 * np.tanh(audio * .27 / audio.std())
    subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-f', 'f32le', '-ar', str(S), '-ac', '2', '-i', '-', '-c:a', 'libvorbis', '-q:a', '3',
                    OUT / f'{name}.ogg'], input=audio.astype('f').tobytes(), check=True)
    print(f'{name}: {length / S:.1f}s, level {audio.std():.3f}, seam {np.abs(audio[0] - audio[-1]).max():.3f}')

if __name__ == '__main__':
    with Pool(3) as pool: pool.map(render, sys.argv[1:] or SONGS)
