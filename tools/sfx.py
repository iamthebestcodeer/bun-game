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
    n = round(S * tail); ir = band(rng.normal(size=n), 300, 4200) * np.exp(-np.arange(n) / S * 9); ir /= np.sqrt((ir ** 2).sum())
    return np.concatenate([x, np.zeros(n)]) + wet * fftconvolve(np.concatenate([x, np.zeros(n)]), ir)[:len(x) + n]
def write(name, x, peak=.8, wet=.16, loop=False):
    x = x if loop else cave(x, wet)
    if not loop: x[-400:] *= np.linspace(1, 0, 400)
    x = np.tanh(x / np.abs(x).max() * 1.25); x *= peak / np.abs(x).max()
    subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-f', 'f32le', '-ar', str(S), '-ac', '1', '-i', '-', '-c:a', 'libvorbis', '-q:a', '4', OUT / f'{name}.ogg'], input=x.astype('f').tobytes(), check=True)

def growl(d, f0, f1):
    t = T(d); f = f0 + (f1 - f0) * t / d; ph = TAU * np.cumsum(f * (1 + .06 * np.sin(TAU * 27 * t))) / S
    return band(np.tanh(2.5 * np.sin(ph) + 1.5 * np.sin(ph * 1.5 + 1) + noise(d) * .6), 60, 1500) * (1 + .5 * np.sin(TAU * 31 * t))
def rumble(d): return band(noise(d), 28, 140, 3) * 3
def gravel(d, n, lo=400, hi=3500):
    x = np.zeros(round(S * d))
    for _ in range(n):
        g = band(noise(.05), rng.uniform(lo, hi * .5), hi) * env(.05, .001, 90) * rng.uniform(.3, 1); i = int(rng.uniform(0, (d - .06) ** .5) ** 2 * S); x[i:i + len(g)] += g[:len(x) - i]
    return x
def chime(notes, gap, d, decay=5): return mix(gap * len(notes) + d, *[(i * gap, bell(key(k), d, decay), .8) for i, k in enumerate(notes)])

SOUNDS = {
    'jump': lambda: (mix(.24, (0, sweep(260, 760, .15, .6) * env(.15, .004, 13), 1), (0, sweep(520, 1500, .13, .6) * env(.13, .004, 18), .3), (0, band(noise(.12), 900, 5000) * env(.12, .01, 26), .22)), .5, .1),
    'land': lambda: (mix(.2, (0, sweep(190, 70, .12, .5) * env(.12, .001, 26), 1), (0, band(noise(.08), 200, 1900) * env(.08, .001, 55), .7), (.01, gravel(.15, 7), .35)), .55, .1),
    'break': lambda: (mix(.6, (0, band(noise(.2), 90, 900) * env(.2, .001, 17), 1), (0, gravel(.55, 34), .9), (0, sweep(130, 45, .3) * env(.3, .002, 9), .8)), .62, .2),
    'crack': lambda: (mix(.14, (0, gravel(.12, 8, 1200, 7000), 1), (0, sweep(900, 300, .03) * env(.03, .001, 60), .4)), .4, .1),
    'spring': lambda: (mix(.6, (0, (lambda t: np.sin(TAU * np.cumsum(230 + 520 * t / .55 + 75 * np.sin(TAU * 17 * t) * np.exp(-t * 5)) / S))(T(.55)) * env(.55, .003, 5), 1), (0, sweep(110, 330, .16) * env(.16, .002, 12), .6)), .68, .16),
    'carrot': lambda: (mix(.34, (0, bell(key(84), .16, 14), .8), (.055, bell(key(91), .28, 10), 1), (0, band(noise(.05), 2500) * env(.05, .001, 70), .25)), .5, .14),
    'gold': lambda: (chime([84, 88, 91, 96], .055, .55, 6), .62, .22),
    'bubble': lambda: (mix(.5, (0, sweep(300, 900, .25) * env(.25, .02, 7), .9), (.1, sweep(500, 1400, .25) * env(.25, .02, 8), .5), (.18, bell(key(88), .3, 8), .5)), .62, .22),
    'rocket': lambda: ((lambda t: mix(1.9, (0, band(noise(1.9), 90, 1500) * np.minimum(1, t / .07) * np.exp(-t * .9), 1), (0, sweep(70, 300, 1.9, .5) * np.exp(-t * 1.2), .7), (0, sweep(400, 1700, .5) * env(.5, .01, 5), .22)))(T(1.9)), .72, .16),
    'freeze': lambda: (mix(.95, (0, chime([100, 96, 93, 88, 84], .045, .5, 7), .7), (0, band(noise(.7), 3500) * env(.7, .02, 6), .4), (0, gravel(.4, 14, 2500, 9000), .4)), .62, .28),
    'magnet': lambda: (mix(.6, (0, sweep(180, 540, .5) * (1 + .6 * np.sin(TAU * 24 * T(.5))) * env(.5, .02, 4), 1), (0, sweep(360, 1080, .5) * env(.5, .02, 5), .35)), .58, .16),
    'pop': lambda: (mix(.4, (0, band(noise(.07), 700) * env(.07, .001, 50), 1), (0, sweep(1300, 260, .14, .4) * env(.14, .001, 17), 1), (.04, gravel(.25, 12, 2500, 9000), .3)), .72, .22),
    'hit': lambda: (mix(.5, (0, sweep(330, 60, .22, .4) * env(.22, .001, 11), 1.1), (0, band(noise(.14), 250, 3000) * env(.14, .001, 24), .9), (.05, tone(240, .3, 8, (1, .6, .5, .3), bend=-14), .5)), .82, .14),
    'smash': lambda: (mix(.5, (0, band(noise(.18), 150, 4200) * env(.18, .001, 18), 1), (0, sweep(260, 80, .2) * env(.2, .001, 12), 1), (.03, bell(key(79), .3, 9), .35), (.03, bell(key(86), .3, 9), .3)), .75, .18),
    'lash': lambda: (mix(.3, (0, sweep(240, 1250, .08) * env(.08, .003, 8), .8), (.05, band(noise(.09), 900, 6500) * env(.09, .001, 40), .9), (.1, sweep(700, 200, .13) * env(.13, .004, 14), .5)), .55, .14),
    'shatter': lambda: (mix(.6, (0, gravel(.5, 30, 2400, 11000), 1), (0, chime([98, 103, 95], .02, .3, 13), .5)), .62, .26),
    'warn': lambda: (mix(.85, (0, band(noise(.8), 2600, 8000) * np.sin(np.pi * T(.8) / .8) ** 1.5, .65), (0, growl(.8, 60, 105) * np.sin(np.pi * T(.8) / .8), .8)), .7, .24),
    'strike': lambda: (mix(.75, (0, growl(.55, 170, 65) * env(.55, .01, 4), 1), (0, band(noise(.3), 300, 5000) * env(.3, .02, 11), .6), (.13, band(noise(.05), 700) * env(.05, .001, 80), 1.6), (.13, sweep(180, 60, .1) * env(.1, .001, 20), 1.4)), .88, .2),
    'beaten': lambda: (mix(1.9, (0, chime([72, 76, 79, 84, 88, 91], .085, .9, 3.6), 1), (.51, chime([84, 88, 91, 96], 0.0, 1.2, 3), .5), (0, growl(.7, 130, 40) * env(.7, .01, 5), .4)), .8, .26),
    'biome': lambda: (mix(1.9, (0, chime([67, 74, 79, 83, 86], .1, 1.3, 2.6), 1), (0, rumble(1.1) * env(1.1, .1, 3), .35)), .66, .4),
    'flow': lambda: (mix(.6, (0, chime([79, 84, 88], .05, .4, 7), .9), (0, sweep(400, 1500, .3) * env(.3, .03, 7), .3)), .6, .2),
    'flowlost': lambda: (mix(.4, (0, sweep(620, 230, .32) * env(.32, .006, 7), 1), (0, sweep(465, 172, .32) * env(.32, .006, 7), .5)), .42, .14),
    'surge': lambda: ((lambda t: mix(2.3, (0, rumble(2.3) * np.sin(np.pi * t / 2.3) ** .7, 1.4), (0, growl(2.3, 42, 66) * np.sin(np.pi * t / 2.3), .55), *[(i * .36, tone(330, .3, 6, (1, .5, .5, .3)) + tone(466, .3, 6, (1, .5, .4)), .32) for i in range(4)]))(T(2.3)), .85, .24),
    'close': lambda: (mix(.5, (0, band(noise(.4), 500, 4500) * np.sin(np.pi * T(.4) / .4) ** 2, .9), (.12, bell(key(91), .3, 9), .4)), .5, .16),
    'death': lambda: (mix(1.5, (0, sweep(720, 90, .8, .7) * env(.8, .005, 3.4), .8), (0, band(noise(1.3), 70, 900) * env(1.3, .03, 3.2), 1.2), (.05, gravel(1.2, 44, 250, 1700), .6), (0, rumble(1.2) * env(1.2, .01, 3), .9)), .88, .22),
    'result': lambda: (mix(1.4, *[(i * .15, tone(key(k), .5, 5, (1, .5, .25, .12)), .7) for i, k in enumerate((67, 63, 60))], (.45, tone(key(48), .9, 3, (1, .5, .3)), .8)), .55, .26),
    'best': lambda: (mix(2.2, *[(at, tone(key(k), d, 3.2, (1, .6, .4, .25, .12), .008) + .6 * tone(key(k - 5), d, 3.4, (1, .5, .3)), .5) for at, k, d in ((0, 72, .2), (.13, 72, .2), (.26, 72, .2), (.39, 79, .5), (.65, 76, .3), (.82, 84, 1.2))], (.82, chime([84, 88, 91, 96], .06, .9, 4), .5)), .74, .24),
    'surface': lambda: (mix(3.2, *[(i * .13, tone(key(k), 1.6, 1.8, (1, .5, .35, .2), .012), .38) for i, k in enumerate((60, 64, 67, 72, 76, 79, 84, 88))], (1.04, chime([96, 91, 88, 91, 96, 100], .11, 1.2, 3), .5)), .8, .4),
    'tick': lambda: (mix(.07, (0, sweep(950, 700, .045) * env(.045, .001, 45), 1)), .26, .04),
    'ok': lambda: (mix(.2, (0, tone(key(79), .09, 18), .8), (.055, tone(key(86), .13, 17), 1)), .45, .1),
    'back': lambda: (mix(.2, (0, tone(key(79), .08, 18), .8), (.05, tone(key(72), .13, 16), 1)), .4, .1),
    'buy': lambda: (mix(.8, (0, chime([79, 83, 86, 91], .06, .5, 7), 1), (.24, gravel(.2, 10, 3500, 10000), .3)), .62, .2),
    'deny': lambda: (mix(.26, (0, tone(165, .1, 9, (1, .6, .5, .4)), 1), (.11, tone(139, .14, 9, (1, .6, .5, .4)), 1)), .42, .06),
    'feat': lambda: (mix(1.3, (0, chime([76, 79, 83, 88], .09, .8, 4.5), 1), (.27, tone(key(88), .6, 5), .3)), .62, .28),
}
def lava():
    """A seamless bubbling bed, played louder as the lava gets close."""
    d = 7; n = S * d; x = band(rng.normal(size=n + S), 35, 260, 2) * 1.2
    for _ in range(85):
        f = rng.uniform(90, 330); L = rng.uniform(.05, .16); b = sweep(f, f * rng.uniform(1.5, 2.6), L) * np.sin(np.pi * T(L) / L) * rng.uniform(.1, .5); i = int(rng.uniform(0, n - S)); x[i:i + len(b)] += b * 2
    fade = np.linspace(0, 1, S); x[:S] = x[:S] * np.sqrt(fade) + x[n:n + S] * np.sqrt(1 - fade); return x[:n]
if __name__ == '__main__':
    made = {name: fn() for name, fn in SOUNDS.items()}
    with ThreadPoolExecutor(4) as pool:
        jobs = [pool.submit(write, name, x, peak, wet) for name, (x, peak, wet) in made.items()] + [pool.submit(write, 'lava', lava(), .7, 0, True)]
        for j in jobs: j.result()
    print(len(made) + 1, 'sounds')
