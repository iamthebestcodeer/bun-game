#!/usr/bin/env python3
"""Synthesizes every sound effect at 44.1 kHz. Needs numpy, scipy and ffmpeg."""
import subprocess, numpy as np
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from scipy.signal import butter, sosfilt, fftconvolve

S = 44100; OUT = Path(__file__).resolve().parent.parent / 'assets/sfx'; OUT.mkdir(parents=True, exist_ok=True)
rng = np.random.default_rng(8); TAU = 2 * np.pi
T = lambda d: np.arange(round(S * d)) / S
def band(x, lo=None, hi=None, order=2):
    if lo: x = sosfilt(butter(order, lo, 'high', fs=S, output='sos'), x)
    if hi: x = sosfilt(butter(order, hi, 'low', fs=S, output='sos'), x)
    return x
noise = lambda d: rng.normal(size=round(S * d))
def sweep(f0, f1, d, curve=1.0): t = T(d); return np.sin(TAU * np.cumsum(f0 + (f1 - f0) * (t / d) ** curve) / S)
def env(d, attack=.003, decay=8): t = T(d); return (1 - np.exp(-t / attack)) * np.exp(-t * decay) * np.minimum(1, (d - t) / .012)
def tone(f, d, decay=9, shape=(1, .3, .12), attack=.003, bend=0):
    t = T(d); ph = TAU * f * (t + bend * (1 - np.exp(-t * 30)) / 30); return sum(a * np.sin(ph * (i + 1)) for i, a in enumerate(shape)) * env(d, attack, decay)
def bell(f, d, decay=5): t = T(d); return sum(a * np.sin(TAU * f * r * t) * np.exp(-t * decay * r ** .7) for r, a in ((1, 1), (2.0, .4), (3.01, .25), (5.4, .12))) * np.minimum(1, t / .002) * np.minimum(1, (d - t) / .02)
def mix(d, *parts):
    out = np.zeros(round(S * d) + S)
    for at, x, g in parts: i = round(at * S); out[i:i + len(x)] += x[:len(out) - i] * g
    return out[:round(S * d)]
key = lambda k: 440 * 2 ** ((k - 69) / 12)
def cave(x, wet=.16, tail=.55):
    n = round(S * tail); ir = band(rng.normal(size=n), 250, 2200) * np.exp(-np.arange(n) / S * 10) * np.minimum(1, np.arange(n) / S / .02); ir /= np.sqrt((ir ** 2).sum())
    return np.concatenate([x, np.zeros(n)]) + .6 * wet * fftconvolve(np.concatenate([x, np.zeros(n)]), ir)[:len(x) + n]
def write(name, x, peak=.8, wet=.16, loop=False):
    x = x if loop else cave(x, wet)
    if not loop: x[-400:] *= np.linspace(1, 0, 400)
    x = x * peak / np.abs(x).max()
    subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-f', 'f32le', '-ar', str(S), '-ac', '1', '-i', '-', '-c:a', 'libvorbis', '-q:a', '4', OUT / f'{name}.ogg'], input=x.astype('f').tobytes(), check=True)

# Everything is built from round, pitched parts. Bare noise reads as static or clatter, so it only appears as a quiet, dull puff.
def knock(f, d=.16, decay=26): t = T(d); return (np.sin(TAU * f * (t + .012 * (1 - np.exp(-t * 60)))) + .22 * np.sin(TAU * f * 3.9 * t) * np.exp(-t * 45)) * env(d, .002, decay)
def plop(f0, f1, d): return sweep(f0, f1, d, 1.6) * np.sin(np.pi * np.minimum(1, T(d) / d) ** .6) ** 1.5
def puff(d, hi=800): return band(noise(d), 120, hi, 3) * env(d, .012, 5 / d) * 1.5
def purr(d, f0, f1): t = T(d); f = f0 + (f1 - f0) * t / d; ph = TAU * np.cumsum(f * (1 + .02 * np.sin(TAU * 7 * t))) / S; return np.sin(ph) + .5 * np.sin(2 * ph) + .25 * np.sin(3 * ph) + .1 * np.sin(4 * ph)
def swell(x, power=1.3): n = len(x); return x * np.sin(np.pi * np.arange(n) / n) ** power
def chime(notes, gap, d, decay=5): return mix(gap * len(notes) + d, *[(i * gap, bell(key(k), d, decay), .8) for i, k in enumerate(notes)])

SOUNDS = {
    'jump': lambda: (mix(.22, (0, sweep(290, 620, .17, .7) * env(.17, .006, 13), 1), (0, sweep(580, 1240, .12, .7) * env(.12, .006, 22), .14)), .42, .08),
    'land': lambda: (mix(.18, (0, sweep(170, 85, .13, .5) * env(.13, .003, 22), 1), (0, knock(247, .1, 40), .22), (0, puff(.1, 700), .12)), .42, .06),
    'break': lambda: (mix(.42, (0, knock(196), .9), (.055, knock(165), .7), (.105, knock(220, .14), .4), (.17, knock(131, .2, 20), .6), (0, puff(.3, 600), .16)), .4, .1),
    'crack': lambda: (mix(.2, (0, knock(587, .09, 45), .8), (.06, knock(494, .1, 40), 1)), .28, .08),
    'spring': lambda: (mix(.6, (0, (lambda t: np.sin(TAU * np.cumsum(230 + 520 * t / .55 + 75 * np.sin(TAU * 17 * t) * np.exp(-t * 5)) / S))(T(.55)) * env(.55, .003, 5), 1), (0, sweep(110, 330, .16) * env(.16, .002, 12), .6)), .68, .16),
    'carrot': lambda: (mix(.34, (0, bell(key(84), .16, 14), .8), (.055, bell(key(91), .28, 10), 1)), .45, .12),
    'gold': lambda: (chime([84, 88, 91, 96], .055, .55, 6), .62, .22),
    'bubble': lambda: (mix(.5, (0, sweep(300, 900, .25) * env(.25, .02, 7), .9), (.1, sweep(500, 1400, .25) * env(.25, .02, 8), .5), (.18, bell(key(88), .3, 8), .5)), .62, .22),
    'rocket': lambda: (mix(1.7, (0, band(noise(1.7), 90, 650, 3) * env(1.7, .12, 2.2), .9), (0, sweep(90, 330, 1.6, .6) * env(1.6, .05, 1.8), .9), (0, sweep(330, 1100, .55) * env(.55, .02, 5), .3)), .6, .12),
    'freeze': lambda: (mix(1.0, (0, chime([100, 96, 93, 88, 84], .045, .5, 7), .8), (.1, chime([103, 98, 95], .09, .45, 9), .25), (0, swell(band(noise(.5), 1500, 4000)), .05)), .55, .26),
    'magnet': lambda: (mix(.6, (0, sweep(200, 520, .5) * (1 + .25 * np.sin(TAU * 9 * T(.5))) * env(.5, .03, 4), 1), (0, sweep(400, 1040, .5) * env(.5, .03, 6), .25)), .5, .14),
    'pop': lambda: (mix(.4, (0, sweep(980, 300, .13, .4) * env(.13, .002, 18), 1), (.05, plop(520, 1050, .08), .5), (.11, plop(700, 1350, .07), .35), (.02, bell(key(91), .3, 10), .25)), .6, .16),
    'hit': lambda: (mix(.45, (0, sweep(330, 85, .24, .5) * env(.24, .002, 10), 1.1), (.06, tone(247, .28, 9, (1, .4, .15), bend=-12), .5), (0, puff(.14, 1100), .25)), .68, .1),
    'smash': lambda: (mix(.5, (0, sweep(260, 95, .18) * env(.18, .002, 14), 1), (0, puff(.16, 1200), .22), (.03, bell(key(79), .3, 9), .4), (.06, bell(key(86), .3, 9), .35)), .62, .14),
    'lash': lambda: (mix(.3, (0, plop(260, 950, .1), .8), (.1, sweep(700, 240, .14) * env(.14, .006, 13), .6)), .45, .1),
    'shatter': lambda: (mix(.6, *[(i * .035, bell(key(k), .35, 12), g) for i, (k, g) in enumerate(((103, .9), (98, .8), (100, .6), (95, .6), (91, .5), (88, .3)))]), .48, .2),
    'warn': lambda: (mix(.85, (0, swell(purr(.42, 87, 98)), .9), (.36, swell(purr(.46, 104, 123)), 1)), .6, .16),
    'strike': lambda: (mix(.6, (0, purr(.4, 150, 65) * env(.4, .015, 6), .7), (.13, sweep(190, 65, .18) * env(.18, .002, 15), 1.2), (.13, knock(330, .1, 40), .35), (0, puff(.25, 1000), .2)), .72, .12),
    'beaten': lambda: (mix(1.9, (0, chime([72, 76, 79, 84, 88, 91], .085, .9, 3.6), 1), (.51, chime([84, 88, 91, 96], 0.0, 1.2, 3), .5)), .7, .24),
    'biome': lambda: (mix(1.9, (0, chime([67, 74, 79, 83, 86], .1, 1.3, 2.6), 1), (0, swell(sweep(98, 98, 1.4)), .3)), .6, .34),
    'flow': lambda: (mix(.6, (0, chime([79, 84, 88], .05, .4, 7), .9), (0, sweep(400, 1500, .3) * env(.3, .03, 7), .3)), .6, .2),
    'flowlost': lambda: (mix(.4, (0, sweep(620, 230, .32) * env(.32, .006, 7), 1), (0, sweep(465, 172, .32) * env(.32, .006, 7), .5)), .42, .14),
    'surge': lambda: (mix(1.9, (0, swell(sweep(55, 82, 1.8)), .8), (0, swell(sweep(110, 164, 1.8)), .35), *[(at, tone(key(k), .3, 6, (1, .35, .12), .012), .5) for at, k in ((.1, 67), (.3, 72), (.8, 67), (1.0, 72))]), .62, .18),
    'close': lambda: (mix(.5, (0, swell(band(noise(.3), 300, 1600), 2), .3), (.1, bell(key(86), .3, 9), .35), (.17, bell(key(91), .3, 9), .45)), .42, .14),
    'death': lambda: (mix(1.3, (0, sweep(620, 130, .6, .8) * (1 + .12 * np.sin(TAU * 8 * T(.6))) * env(.6, .01, 2.2), .8), (.55, sweep(150, 60, .3, .5) * env(.3, .004, 9), 1.1), (.55, puff(.4, 500), .3), *[(.68 + i * .1, plop(f, f * 1.9, .09), g) for i, (f, g) in enumerate(((240, .5), (310, .4), (200, .3), (270, .18)))]), .66, .16),
    'result': lambda: (mix(1.4, *[(i * .15, tone(key(k), .5, 5, (1, .5, .25, .12)), .7) for i, k in enumerate((67, 63, 60))], (.45, tone(key(48), .9, 3, (1, .5, .3)), .8)), .55, .26),
    'best': lambda: (mix(2.2, *[(at, tone(key(k), d, 3.2, (1, .6, .4, .25, .12), .008) + .6 * tone(key(k - 5), d, 3.4, (1, .5, .3)), .5) for at, k, d in ((0, 72, .2), (.13, 72, .2), (.26, 72, .2), (.39, 79, .5), (.65, 76, .3), (.82, 84, 1.2))], (.82, chime([84, 88, 91, 96], .06, .9, 4), .5)), .74, .24),
    'surface': lambda: (mix(3.2, *[(i * .13, tone(key(k), 1.6, 1.8, (1, .5, .35, .2), .012), .38) for i, k in enumerate((60, 64, 67, 72, 76, 79, 84, 88))], (1.04, chime([96, 91, 88, 91, 96, 100], .11, 1.2, 3), .5)), .8, .4),
    'tick': lambda: (mix(.07, (0, sweep(950, 700, .045) * env(.045, .001, 45), 1)), .26, .04),
    'ok': lambda: (mix(.2, (0, tone(key(79), .09, 18), .8), (.055, tone(key(86), .13, 17), 1)), .45, .1),
    'back': lambda: (mix(.2, (0, tone(key(79), .08, 18), .8), (.05, tone(key(72), .13, 16), 1)), .4, .1),
    'buy': lambda: (mix(.8, (0, chime([79, 83, 86, 91], .06, .5, 7), 1), (.3, bell(key(98), .4, 9), .3)), .56, .18),
    'deny': lambda: (mix(.26, (0, tone(165, .1, 9, (1, .6, .5, .4)), 1), (.11, tone(139, .14, 9, (1, .6, .5, .4)), 1)), .42, .06),
    'feat': lambda: (mix(1.3, (0, chime([76, 79, 83, 88], .09, .8, 4.5), 1), (.27, tone(key(88), .6, 5), .3)), .62, .28),
}
def lava():
    """A seamless bubbling bed, played louder as the lava gets close."""
    d = 7; n = S * d; x = band(rng.normal(size=n + S), 35, 130, 3) * .5
    for _ in range(48):
        f = rng.uniform(110, 300); L = rng.uniform(.08, .2); b = plop(f, f * rng.uniform(1.5, 2.2), L) * rng.uniform(.1, .45); i = int(rng.uniform(0, n - S)); x[i:i + len(b)] += b
    fade = np.linspace(0, 1, S); x[:S] = x[:S] * np.sqrt(fade) + x[n:n + S] * np.sqrt(1 - fade); return x[:n]
if __name__ == '__main__':
    made = {name: fn() for name, fn in SOUNDS.items()}
    with ThreadPoolExecutor(4) as pool:
        jobs = [pool.submit(write, name, x, peak, wet) for name, (x, peak, wet) in made.items()] + [pool.submit(write, 'lava', lava(), .5, 0, True)]
        for j in jobs: j.result()
    print(len(made) + 1, 'sounds')
