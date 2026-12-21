#!/usr/bin/env python3
"""Draws every picture in the game from code. Needs pycairo, numpy, scipy and Pillow.

    python3 tools/art.py            rebuild assets/gfx
Large surfaces are power-of-two tiles so WebGL 1 can repeat and mipmap them.
Everything else is packed into atlas.png, with rectangles in atlas.txt.
"""
import math, sys, cairo, numpy as np
from pathlib import Path
from PIL import Image
from scipy.ndimage import gaussian_filter, zoom

OUT = Path(__file__).resolve().parent.parent / 'assets/gfx'
OUT.mkdir(parents=True, exist_ok=True)
INK = '#1a0b1e'
TAU = math.tau

def rgb(c, a=1.0):
    if isinstance(c, str):
        c = c.lstrip('#')
        v = [int(c[i:i + 2], 16) / 255 for i in range(0, len(c), 2)]
        return (*v[:3], v[3] if len(v) > 3 else a)
    return (*c[:3], a)

def mix(a, b, t):
    a, b = rgb(a), rgb(b)
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))

class Pad:
    """A small canvas in game units with a handful of inking helpers."""
    def __init__(self, w, h, scale=4):
        self.w, self.h, self.scale = w, h, scale
        self.surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, round(w * scale), round(h * scale))
        self.c = cairo.Context(self.surface)
        self.c.scale(scale, scale)
        self.c.set_line_join(cairo.LINE_JOIN_ROUND)
        self.c.set_line_cap(cairo.LINE_CAP_ROUND)

    def paint(self, paint, alpha=1):
        if isinstance(paint, cairo.Pattern): self.c.set_source(paint)
        else: self.c.set_source_rgba(*rgb(paint, alpha))

    def ellipse(self, x, y, rx, ry, turn=0):
        self.c.save(); self.c.translate(x, y); self.c.rotate(turn); self.c.scale(rx, ry)
        self.c.new_sub_path(); self.c.arc(0, 0, 1, 0, TAU); self.c.close_path(); self.c.restore()

    def poly(self, pts, close=True):
        self.c.new_sub_path()
        for p in pts: self.c.line_to(*p)
        if close: self.c.close_path()

    def smooth(self, pts, close=True):
        """Catmull-Rom through the points, which gives inked shapes a hand-drawn wobble."""
        n = len(pts); self.c.new_sub_path(); self.c.move_to(*pts[0])
        for i in range(n if close else n - 1):
            g = (lambda k: pts[k % n]) if close else (lambda k: pts[max(0, min(n - 1, k))])
            p0, p1, p2, p3 = g(i - 1), g(i), g(i + 1), g(i + 2)
            self.c.curve_to(p1[0] + (p2[0] - p0[0]) / 6, p1[1] + (p2[1] - p0[1]) / 6,
                            p2[0] - (p3[0] - p1[0]) / 6, p2[1] - (p3[1] - p1[1]) / 6, *p2)
        if close: self.c.close_path()

    def fill(self, paint, alpha=1, keep=False):
        self.paint(paint, alpha)
        self.c.fill_preserve() if keep else self.c.fill()

    def ink(self, width=2.0, color=INK, alpha=1, keep=False):
        self.paint(color, alpha); self.c.set_line_width(width)
        self.c.stroke_preserve() if keep else self.c.stroke()

    def shape(self, paint, line=2.0, shade=None, color=INK):
        """Fill the current path, shade inside it, then ink its outline."""
        path = self.c.copy_path()
        self.fill(paint)
        if shade:
            self.c.save(); self.c.append_path(path); self.c.clip(); self.c.new_path(); shade(); self.c.restore()
        if line:
            self.c.new_path(); self.c.append_path(path); self.ink(line, color)
        self.c.new_path()

    def array(self):
        b = np.ndarray((self.surface.get_height(), self.surface.get_stride() // 4, 4), np.uint8, self.surface.get_data())
        self.surface.flush()
        b = b[:, :self.surface.get_width()].astype(np.float32) / 255
        a = b[..., 3:4]
        return np.concatenate([np.where(a > 0, b[..., 2::-1] / np.maximum(a, 1e-5), 0), a], -1)

def linear(x0, y0, x1, y1, *stops):
    g = cairo.LinearGradient(x0, y0, x1, y1)
    for i, s in enumerate(stops):
        at, col, *al = s if isinstance(s, tuple) and not isinstance(s[0], str) else (i / (len(stops) - 1), s)
        g.add_color_stop_rgba(at, *rgb(col, al[0] if al else 1))
    return g

def radial(x, y, r, *stops):
    g = cairo.RadialGradient(x, y, 0, x, y, r)
    for at, col, al in stops: g.add_color_stop_rgba(at, *rgb(col, al))
    return g

def save(name, a):
    # Bleed colour into transparent pixels so bilinear filtering never shows a dark fringe.
    if a.shape[2] == 4:
        al = a[..., 3:4]
        soft = gaussian_filter(a[..., :3] * al, (5, 5, 0)) / np.maximum(gaussian_filter(al, (5, 5, 0)), 1e-3)
        a = np.concatenate([np.where(al > .004, a[..., :3], np.clip(soft, 0, 1)), al], -1)
    Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / name, compress_level=6)

# ---------------------------------------------------------------- environments

BIOMES = [
    dict(name='hollow', hi='#7391cf', mid='#445a9c', low='#222c5c', deep='#0b0d20', back='#27376f', far='#0c1027', glow='#5a86d8', a1='#a5ec7d', a2='#3c9a58'),
    dict(name='ghost', hi='#c792ee', mid='#7d4bb3', low='#40266e', deep='#120824', back='#4a2a80', far='#150a2c', glow='#a56bea', a1='#8ff4ff', a2='#ff9df2'),
    dict(name='glowcap', hi='#5fd0b4', mid='#27807a', low='#13464d', deep='#05161a', back='#14595a', far='#051a1f', glow='#37c2a4', a1='#ff78b4', a2='#ffd977'),
    dict(name='frost', hi='#e4f8ff', mid='#86bfe6', low='#4376b2', deep='#0b1c38', back='#3872ab', far='#0f2a50', glow='#8fd4ff', a1='#ffffff', a2='#a8e6ff'),
    dict(name='forge', hi='#b8624a', mid='#6d3134', low='#381923', deep='#10060a', back='#6b2418', far='#1b080a', glow='#ff7a2e', a1='#ffc04a', a2='#ff5a1f'),
    dict(name='sky', hi='#f3e3cc', mid='#a994ad', low='#5d4f7e', deep='#171640', back='#3f4aa6', far='#12143f', glow='#a9a5ff', a1='#fff0b8', a2='#8bd08a'),
]

def blob(rng, r, n=9, rough=.16, angular=False, sx=1, sy=1):
    pts = []
    for i in range(n):
        a = i / n * TAU + rng.uniform(-.12, .12)
        q = r * (1 + rng.uniform(-rough, rough))
        pts.append((math.cos(a) * q * sx, math.sin(a) * q * sy))
    return pts

def edge_curve(rng, H):
    """How far the wall pushes into the shaft at each height, periodic so the tile repeats."""
    k = [(m, rng.uniform(0, TAU), rng.uniform(.4, 1) / m ** .55) for m in (1, 2, 3, 5, 8)]
    return lambda y: sum(a * math.sin(TAU * m * y / H + p) for m, p, a in k)

def wall(b, i):
    """The left wall. The right one is the same picture flipped."""
    S, W, H = 3, 512 / 3, 2048 / 3
    p = Pad(W, H, S); rng = np.random.default_rng(40 + i)
    curve = edge_curve(rng, H); lip = 150
    face = lambda y: lip + curve(y) * 5
    def each(y, fn, reach=130):
        for dy in (-H, 0, H):
            if -reach < y + dy < H + reach:
                p.c.save(); p.c.translate(0, y + dy); fn(); p.c.restore()
    # The mass of rock behind the boulders
    pts = [(-10, -20)] + [(face(y) - 5, y) for y in np.linspace(-20, H + 20, 70)] + [(-10, H + 20)]
    p.smooth(pts); p.shape(b['low'], 0)
    style = b['name']
    if style == 'forge' or style == 'sky':
        # Basalt columns, or the dressed stone of a ruined tower
        course = H / (18 if style == 'sky' else 13)
        for row in range(-1, round(H / course) + 1):
            row_rng = np.random.default_rng(900 + i * 50 + row % round(H / course))
            x = face((row % round(H / course)) * course) + row_rng.uniform(-3, 2)
            y = row * course
            while x > 20:
                w = row_rng.uniform(26, 44) if style == 'sky' else row_rng.uniform(17, 27)
                h = course + 1
                pts = [(x - w + 1.5, y + 2), (x - 3, y + 1), (x, y + 5), (x + row_rng.uniform(-2, 1), y + h - 5), (x - 4, y + h - 1), (x - w + 2, y + h - 2)]
                lit = max(0, (x - 45) / 110)
                p.poly(pts)
                tone = mix(b['low'], b['mid'], lit * row_rng.uniform(.75, 1.15) if lit else 0)
                def shade(x=x, w=w, y=y, h=h, lit=lit):
                    p.c.rectangle(x - w, y, w, 5); p.fill(b['hi'], .5 * lit)
                    p.c.rectangle(x - 5, y, 6, h); p.fill(b['hi'], .75 * lit)
                    p.c.rectangle(x - w, y + h - 8, w, 9); p.fill(INK, .28)
                    for _ in range(3):
                        cx, cy = x - row_rng.uniform(4, w), y + row_rng.uniform(5, h - 5)
                        p.smooth([(cx, cy), (cx + row_rng.uniform(-5, 5), cy + 5), (cx + row_rng.uniform(-6, 6), cy + 11)], False); p.ink(.9, INK, .5)
                p.shape(tone, 1.7, shade)
                x -= w
        if style == 'forge':
            for _ in range(15):
                y0, x0 = rng.uniform(0, H), rng.uniform(95, 148)
                steps = [(0, 0)]
                for _ in range(5): steps.append((steps[-1][0] + rng.uniform(-9, 5), steps[-1][1] + rng.uniform(5, 14)))
                def crack(steps=steps, x0=x0):
                    for w, col, al in ((7, b['a2'], .22), (3.4, b['a2'], .9), (1.4, b['a1'], 1)):
                        p.smooth([(x0 + a, q) for a, q in steps], False); p.ink(w, col, al)
                each(y0, crack)
    else:
        # Boulders, stacked from the back to the front
        boulders = [(rng.uniform(0, H), d) for d in np.linspace(0, 1, 92)]
        for y, depth in boulders:
            r = rng.uniform(17, 34) * (1.1 - .3 * depth)
            x = face(y) - r * rng.uniform(.72, .95) - (1 - depth) * rng.uniform(10, 105)
            ang = style in ('ghost', 'frost')
            pts = blob(rng, r, 6 if ang else 10, .22 if ang else .1, sx=.92, sy=rng.uniform(.8, 1.35))
            lit = float(np.clip((x - 25) / 105, 0, 1)) ** 1.4
            tone = mix(b['low'], b['mid'], lit * rng.uniform(.7, 1.1))
            cracks = [[(rng.uniform(-r * .5, r * .5), rng.uniform(-r * .6, r * .2)) for _ in range(1)][0] for _ in range(3)]
            wob = rng.uniform(-4, 4, 6)
            def draw(pts=pts, x=x, r=r, lit=lit, tone=tone, cracks=cracks, wob=wob):
                p.c.translate(x, 0)
                (p.poly if ang else p.smooth)(pts)
                def shade():
                    p.c.rectangle(-60, -60, 120, 120)
                    p.fill(linear(r, -r * .7, -r * .6, r, (0, b['hi'], .95 * lit), (.33, b['hi'], .28 * lit), (.55, b['mid'], 0), (1, INK, .45)))
                    if ang:
                        a, c, d = pts[0], pts[2], pts[4]
                        p.poly([a, (wob[0], wob[1]), pts[1]]); p.fill(b['hi'], .35 * lit)
                        p.poly([c, (wob[0], wob[1]), d, pts[3]]); p.fill(INK, .16)
                        for q in (a, c, d): p.poly([q, (wob[0], wob[1])], False); p.ink(.8, b['hi'], .4 * lit)
                    else:
                        for j, (cx, cy) in enumerate(cracks):
                            p.smooth([(cx, cy), (cx + wob[j], cy + 5), (cx + wob[j + 1], cy + 10), (cx + wob[j + 2], cy + 14)], False); p.ink(.95, INK, .5)
                p.shape(tone, 1.9, shade)
            each(y, draw)
    # Dressing on the lip
    for k in range(17 if style != 'forge' else 0):
        y = (k + rng.uniform(.1, .8)) * H / 17; x = face(y); s = rng.uniform(.7, 1.25); t = rng.uniform(-1, 1)
        def dress(x=x, s=s, t=t, k=k):
            p.c.translate(x - 5, 0); p.c.scale(s, s)
            if style == 'hollow':
                pts = [(-22, -3), (-10, -8), (4, -6), (9, 0), (7, 9), (3, 5), (0, 15), (-4, 7), (-8, 11), (-12, 4), (-18, 7), (-24, 3)]
                p.smooth(pts); p.shape(b['a2'], 1.6, lambda: (p.smooth([(-24, -4), (-10, -9), (5, -7), (9, -1), (0, 1), (-9, -1), (-22, 1)]), p.fill(b['a1'])))
                if k % 3 == 0:
                    for q in range(3):
                        p.c.move_to(-8 + q * 5, 6); p.c.rel_curve_to(3 * t, 12, -4, 18, t * 5, 26 + q * 6); p.ink(1.5, b['a2'])
                        for l in range(3): p.ellipse(-8 + q * 5 + t * l, 14 + l * 7, 2.6, 1.5, .6 * (-1) ** l); p.shape(b['a1'], .7)
            elif style == 'ghost':
                for a, L in ((-.5, 17), (.35, 24), (.95, 15)):
                    p.c.save(); p.c.rotate(a + t * .2)
                    col = b['a1'] if (k + int(L)) % 2 else b['a2']
                    p.poly([(-4, 4), (-5, -L * .6), (0, -L), (5, -L * .62), (4, 4)])
                    p.shape(mix(col, b['mid'], .25), 1.5, lambda: (p.poly([(-5, 5), (-5, -L * .6), (0, -L), (-.5, 5)]), p.fill('#ffffff', .55)))
                    p.c.restore()
            elif style == 'glowcap':
                for a, L, r in ((.55, 15, 9), (1.1, 9, 6)):
                    tipx, tipy = L * math.sin(a) * 1.3, -L * math.cos(a)
                    p.c.move_to(-6, 4); p.c.curve_to(0, 4, tipx, 4, tipx, tipy); p.ink(5.4); p.c.move_to(-6, 4); p.c.curve_to(0, 4, tipx, 4, tipx, tipy); p.ink(3, '#e8ffe9')
                    cap(p, tipx, tipy, r, b['a1'] if k % 2 else b['a2'])
            elif style == 'frost':
                for q in range(5):
                    L = (11, 24, 15, 30, 10)[(q + k) % 5]
                    p.poly([(-16 + q * 5.6, 0), (-10 + q * 5.6, 0), (-13 + q * 5.6 + t, L)])
                    p.shape(linear(0, 0, 0, L, '#ffffff', b['a2']), 1.3)
                p.smooth([(-26, 1), (-20, -7), (-6, -9), (8, -7), (14, 0), (8, 4), (-6, 3), (-20, 5)]); p.shape('#ffffff', 1.6, lambda: (p.c.rectangle(-30, 0, 60, 9), p.fill(b['mid'], .6)))
            else:
                p.c.move_to(-8, -8); p.c.rel_curve_to(10, 10, 2 * t, 26, 9 + 4 * t, 44); p.ink(1.8, '#355f4a')
                for l in range(7): p.ellipse(-3 + 10 * math.sin(l * .5) + (-1) ** l * 3, l * 7 - 5, 3.9, 2.4, .8 * (-1) ** l); p.shape(b['a2'], .9)
        each(y, dress)
    a = p.array()
    # Sink the far side into darkness so any window width can continue it with a flat colour.
    x = np.linspace(0, W, a.shape[1])[None, :, None]
    t = np.clip((x - 4) / 118, 0, 1) ** 1.25
    a[..., :3] = np.array(rgb(b['deep'])[:3]) * (1 - t) + a[..., :3] * t
    grain = gaussian_filter(rng.normal(size=a.shape[:2]), 1.1, mode='wrap')[..., None]
    a[..., :3] *= 1 + grain * .055
    save(f'wall{i}.png', a)

def cap(p, x, y, r, col, line=1.6):
    p.c.save(); p.c.translate(x, y)
    p.smooth([(-r, 1), (-r * .82, -r * .62), (0, -r), (r * .82, -r * .62), (r, 1), (r * .5, r * .28), (0, r * .36), (-r * .5, r * .28)])
    def shade():
        p.ellipse(-r * .1, r * .5, r, r * .55); p.fill(INK, .2)
        for dx, dy, q in ((-.42, -.42, .2), (.2, -.62, .16), (.55, -.2, .15), (0, -.12, .12)): p.ellipse(dx * r, dy * r, q * r, q * r * .75); p.fill('#ffffff', .85)
        p.ellipse(-r * .4, -r * .75, r * .5, r * .14, -.4); p.fill('#ffffff', .4)
    p.shape(col, line, shade); p.c.restore()

def backdrop(b, i):
    """Two layers behind the action: an opaque far wall and a nearer see-through one."""
    N, S = 1024, 1024 / 340
    rng = np.random.default_rng(70 + i); H = 340
    yy, xx = np.mgrid[0:N, 0:N] / S
    centre = np.exp(-((xx - 170) / 92) ** 2)[..., None]
    base = np.array(rgb(b['far'])[:3]) * (1 - centre) + np.array(rgb(b['back'])[:3]) * centre * .82
    def layer(count, size, col, alpha, blur, place, seed):
        p = Pad(H, H, S); r2 = np.random.default_rng(seed)
        for _ in range(count):
            y, x, r = r2.uniform(0, H), place(r2), r2.uniform(*size)
            pts = blob(r2, r, 7 if b['name'] in ('ghost', 'frost', 'forge') else 11, .22, sx=.8, sy=1.5)
            for dy in (-H, 0, H):
                p.c.save(); p.c.translate(x, y + dy)
                (p.poly if b['name'] in ('ghost', 'frost', 'forge') else p.smooth)(pts); p.fill(col, alpha)
                p.c.restore()
        a = p.array(); a[..., :3] *= a[..., 3:4]
        return gaussian_filter(a, (blur, blur, 0), mode=['wrap', 'nearest', 'nearest'])
    def over(base, a): return base * (1 - a[..., 3:4]) + a[..., :3]
    side = lambda spread: (lambda r: (lambda q: q if r.random() < .5 else 340 - q)(r.uniform(-10, spread)))
    if b['name'] == 'sky':
        base = np.array(rgb(b['far'])[:3]) * .75 + np.array(rgb(b['back'])[:3]) * .28 + 0 * centre
        band = np.sin((yy + 26 * np.sin(xx / 340 * TAU)) / H * TAU) * .5 + .5
        base = base + (band[..., None] ** 3) * np.array(rgb('#6a4fc0')[:3]) * .26
        n = gaussian_filter(rng.normal(size=(N, N)), 34, mode='wrap'); n /= n.std()
        base = base + np.clip(n, 0, 3)[..., None] * np.array([.05, .035, .11]) * (band[..., None])
        p = Pad(H, H, S)
        for _ in range(230):
            x, y, r = rng.uniform(0, H), rng.uniform(2, H - 2), rng.choice([.35, .5, .8], p=[.6, .3, .1])
            p.ellipse(x, y, r, r); p.fill(['#ffffff', '#ffe9b0', '#bcd4ff'][rng.integers(3)], rng.uniform(.4, 1))
            if r > .7:
                for q in ((3.2, .3), (.3, 3.2)): p.ellipse(x, y, *q); p.fill('#ffffff', .7)
        a = p.array(); a[..., :3] *= a[..., 3:4]; base = over(base, a)
    else:
        base = over(base, layer(34, (24, 52), mix(b['back'], b['glow'], .25), .28, 9, lambda r: r.uniform(20, 320), 1 + i))
        base = over(base, layer(30, (22, 44), mix(b['far'], b['back'], .55), .8, 5, side(125), 2 + i))
        base = over(base, layer(34, (20, 38), mix(b['far'], b['back'], .25), .95, 2.4, side(88), 3 + i))
    n = gaussian_filter(rng.normal(size=(N, N)), 2, mode='wrap')[..., None]
    save(f'back{i}.png', np.clip(base * (1 + n * .1), 0, 1))
    # The nearer layer: silhouettes with a little rim of light, one idea per area
    p = Pad(H, H, S); dark = mix(b['far'], b['deep'], .35); rim = mix(b['back'], b['glow'], .35)
    for k in range(9):
        y = (k + rng.uniform(0, .8)) * H / 9; flip = k % 2; s = rng.uniform(.8, 1.35); t = rng.uniform(-1, 1)
        for dy in (-H, 0, H):
            p.c.save()
            if flip: p.c.translate(340, 0); p.c.scale(-1, 1)
            p.c.translate(46, y + dy); p.c.scale(s, s)
            if b['name'] == 'hollow':
                for q in range(4):
                    p.c.move_to(-20, -30 + q * 8); p.c.curve_to(20, -20 + q * 6, 10 + q * 8, 20, 24 + q * 9 + t * 5, 46 + q * 13); p.ink(4.4 - q * .8, rim); p.c.move_to(-20, -31 + q * 8); p.c.curve_to(19, -21 + q * 6, 9 + q * 8, 20, 23 + q * 9 + t * 5, 45 + q * 13); p.ink(4 - q * .8, dark)
            elif b['name'] in ('ghost', 'frost'):
                for a, L, w in ((1.1, 58, 9), (1.6, 44, 7), (.7, 40, 6)):
                    p.c.save(); p.c.rotate(a + t * .2); p.poly([(-w, 8), (-w, -L * .7), (0, -L), (w, -L * .7), (w, 8)]); p.shape(dark, .8, lambda: (p.poly([(-w, 8), (-w, -L * .7), (0, -L), (0, 8)]), p.fill(rim, .5)), rim); p.c.restore()
            elif b['name'] == 'glowcap':
                p.c.move_to(-20, 40); p.c.curve_to(10, 40, 30, 20, 32, -4); p.ink(8, rim); p.c.move_to(-20, 40); p.c.curve_to(10, 40, 30, 20, 32, -4); p.ink(7, dark)
                p.smooth([(4, 0), (8, -16), (32, -28), (57, -16), (62, 0), (48, 5), (32, 6), (16, 5)]); p.shape(dark, .9, lambda: [(p.ellipse(18 + q * 10, -9 - 5 * (q % 2), 3, 2.2), p.fill(b['a1'] if k % 2 else b['a2'], .5)) for q in range(4)], rim)
            elif b['name'] == 'forge':
                for q in range(9):
                    p.ellipse(18 + 5 * math.sin(q * .4), -50 + q * 13, 4, 7.5); p.ink(3.1, rim); p.ellipse(18 + 5 * math.sin(q * .4), -50 + q * 13, 4, 7.5); p.ink(2.5, dark)
            else:
                for q, (x, r) in enumerate(((-6, 20), (18, 25), (44, 18), (64, 11))): p.ellipse(x, 0, r * 1.2, r * .62)
                p.fill('#8f8fe0', .22)
            p.c.restore()
    save(f'mid{i}.png', p.array())

# ---------------------------------------------------------------- sprites

SPRITES = {}
def sprite(name, w, h, scale=4):
    p = Pad(w, h, scale); SPRITES[name] = p; return p

def ledge(b, i, v):
    p = sprite(f'ledge{i}{"ab"[v]}', 95, 38); rng = np.random.default_rng(300 + i * 9 + v); st = b['name']
    p.c.translate(4, 9)
    # Stone body: wall side on the left, broken tip on the right
    pts = [(0, 2), (30, 1), (62, 1), (84, 2), (87, 6), (84, 13), (77, 15), (71, 20), (60, 18), (50, 23), (37, 19), (25, 24), (12, 20), (0, 22)]
    pts = [(x, y + rng.uniform(-1.3, 1.3) * (y > 3)) for x, y in pts]
    (p.poly if st in ('ghost', 'frost', 'forge', 'sky') else p.smooth)(pts)
    def shade():
        p.c.rectangle(-5, -5, 100, 40); p.fill(linear(0, 0, 0, 23, (0, b['hi'], .8), (.45, b['mid'], 0), (1, INK, .5)))
        for x in (17, 34, 49, 66):
            x += rng.uniform(-4, 4); p.smooth([(x, 7), (x + rng.uniform(-3, 3), 12), (x + rng.uniform(-4, 4), 23)], False); p.ink(1.1, INK, .65)
        for x in (9, 27, 57, 75): p.ellipse(x + rng.uniform(-3, 3), 11, 3.5, 1); p.fill(b['hi'], .4)
    p.shape(mix(b['mid'], b['hi'], .15), 2, shade)
    if st == 'hollow':
        top = [(-1, 1), (12, -3), (30, -2), (48, -4), (66, -2), (83, -3), (89, 2), (86, 7), (81, 5), (77, 10), (71, 6), (64, 6), (58, 11), (51, 6), (42, 6), (36, 13), (29, 7), (21, 6), (15, 10), (8, 6), (-1, 8)]
        p.smooth([(x, y + rng.uniform(-1, 1)) for x, y in top])
        p.shape(b['a2'], 2, lambda: (p.smooth([(-4, -6), (92, -6), (90, 1), (80, 2.4), (64, 1.6), (45, 3), (28, 1.8), (10, 3), (-4, 2)]), p.fill(b['a1'])))
        for x in (20, 47, 74): p.c.move_to(x, -2); p.c.rel_line_to(-2, -4); p.c.move_to(x, -2); p.c.rel_line_to(2, -4.5); p.ink(1.4, b['a1'])
    elif st == 'ghost':
        p.poly([(0, 0), (86, 0), (88, 4), (0, 5)]); p.shape(b['hi'], 1.6, lambda: (p.c.rectangle(0, 0, 90, 1.6), p.fill('#ffffff', .6)))
        for x, L, c in ((20, 8, 0), (27, 12, 1), (66, 10, 1), (72, 6, 0)):
            p.poly([(x - 3, 18), (x + 3, 18), (x + 1.5, 18 + L * .55), (x, 18 + L * .8)]); p.shape(b['a1'] if c else b['a2'], 1.2)
    elif st == 'glowcap':
        p.smooth([(-1, 0), (14, -3), (40, -4), (70, -3), (88, 1), (87, 6), (72, 8), (52, 7), (30, 9), (10, 7), (-1, 8)])
        def dots():
            p.c.rectangle(-4, 4, 100, 9); p.fill(INK, .2)
            for x in (10, 26, 45, 63, 78): p.ellipse(x + rng.uniform(-2, 2), 1.4, 3.3, 1.7); p.fill('#ffffff', .8)
        p.shape(b['a1'] if v else '#ff9c6b', 2, dots)
    elif st == 'frost':
        p.smooth([(-1, 0), (12, -4), (34, -3), (55, -5), (76, -3), (88, 1), (85, 6), (70, 5), (62, 9), (50, 5), (33, 6), (24, 10), (12, 6), (-1, 7)])
        p.shape('#ffffff', 2, lambda: (p.c.rectangle(-4, 3.4, 100, 10), p.fill(b['mid'], .55)))
        for x, L in ((16, 9), (42, 12), (56, 8), (70, 10)): p.poly([(x - 2.6, 17), (x + 2.6, 17), (x, 17 + L)]); p.shape(b['a2'], 1.2)
    elif st == 'forge':
        p.poly([(0, 0), (85, 0), (88, 4), (84, 6), (0, 6)]); p.shape('#5b5262', 1.8, lambda: (p.c.rectangle(0, 0, 90, 2), p.fill('#a79db0', .8)))
        for x in (10, 32, 54, 76): p.ellipse(x, 3.4, 1.7, 1.7); p.shape('#d0a878', .9)
        for a in ([(22, 9), (27, 13), (24, 18)], [(60, 9), (57, 13), (63, 17)]):
            for w, c in ((3.6, b['a2']), (1.4, b['a1'])): p.smooth(a, False); p.ink(w, c)
    else:
        p.poly([(-1, -1), (86, -1), (89, 5), (-1, 6)]); p.shape(b['hi'], 1.8, lambda: (p.c.rectangle(-1, 3, 92, 4), p.fill(b['mid'], .7)))
        for x in (12, 48, 71): p.smooth([(x - 8, 1), (x, -3), (x + 8, 0), (x + 5, 5), (x + 1, 9), (x - 4, 4)]); p.shape(b['a2'], 1.3)

def specials():
    # Brittle: a dry, already broken slab with daylight through it
    p = sprite('brittle', 95, 38); p.c.translate(4, 9)
    for x0, w, dy, a in ((0, 27, 1, -.02), (29, 24, 3, .04), (55, 31, 1.5, -.03)):
        p.c.save(); p.c.translate(x0, dy); p.c.rotate(a)
        p.poly([(0, 0), (w - 3, 0), (w, 4), (w - 5, 9), (w - 9, 13), (w * .4, 11), (4, 14), (1, 7)])
        p.shape('#d9b98a', 2, lambda: (p.c.rectangle(0, 7, 40, 9), p.fill('#8a5f4b', .7), p.c.rectangle(0, -1, 40, 3), p.fill('#fff0cf', .75), p.poly([(w * .5, 0), (w * .4, 5), (w * .6, 8), (w * .5, 14)], False), p.ink(1.2, INK, .8)))
        p.c.restore()
    p = sprite('spring', 92, 42); p.c.translate(46, 24)
    p.c.move_to(-9, 14); p.c.curve_to(-6, 5, -7, 0, -7, -4); p.c.line_to(7, -4); p.c.curve_to(7, 0, 6, 5, 9, 14); p.c.close_path()
    p.shape('#fff1dc', 2, lambda: (p.c.rectangle(2, -10, 12, 30), p.fill('#c99a8c', .6)))
    p.smooth([(-41, 0), (-37, -10), (-20, -19), (0, -21), (20, -19), (37, -10), (41, 0), (28, 4), (0, 5), (-28, 4)])
    def shade():
        p.ellipse(0, 6, 44, 8); p.fill('#8c1240', .5)
        for x, y, r in ((-25, -9, 5), (-6, -14, 6), (15, -12, 5), (30, -5, 3.6), (4, -4, 3.4), (-14, -3, 2.8)): p.ellipse(x, y, r, r * .66); p.fill('#fff4e6')
        p.ellipse(-16, -17, 15, 2.2, -.2); p.fill('#ffffff', .5)
    p.shape('#ff4d79', 2.2, shade)
    p = sprite('spike', 18, 26); p.poly([(2, 24), (9, 1.5), (16, 24)]); p.shape('#cfd3e6', 1.9, lambda: (p.poly([(9, 0), (18, 26), (9, 26)]), p.fill('#6c6b8f'), p.poly([(9, 0), (5, 12), (11, 12)]), p.fill('#ffffff')))
    p = sprite('spikebase', 95, 14); p.poly([(4, 2), (91, 2), (91, 10), (88, 12), (4, 12)]); p.shape('#4a4560', 2, lambda: (p.c.rectangle(4, 2, 90, 2.6), p.fill('#8f88ad'), [(p.ellipse(15 + q * 16.2, 7.6, 4.6, 2.2), p.fill(INK)) for q in range(5)]))
    p = sprite('thorns', 95, 34); p.c.translate(4, 20)
    for k in range(3):
        pts = [(x, 4 * math.sin(x * .13 + k * 2.1) - 4 + k * 2) for x in range(0, 90, 6)]
        p.smooth(pts, False); p.ink(7); p.smooth(pts, False); p.ink(4, ('#8c2f5b', '#b43a62', '#d2536b')[k])
        for q in range(1, len(pts) - 1, 2):
            x, y = pts[q]; d = -1 if (q + k) % 4 else 1
            p.poly([(x - 3, y), (x + 3, y), (x + 1, y + d * 10)]); p.shape('#ffe0c2', 1.4)
    p = sprite('phase', 95, 38); p.c.translate(4, 9)
    p.poly([(0, 2), (12, -1), (40, 0), (72, -1), (87, 4), (74, 12), (58, 14), (45, 23), (33, 14), (14, 15), (2, 10)])
    p.shape(linear(0, 0, 87, 20, '#8ff4ff', '#b18cff', '#ff9df2'), 2, lambda: ([(p.poly(q), p.fill('#ffffff', al)) for q, al in (([(0, 2), (12, -1), (20, 8), (14, 15)], .5), ([(40, 0), (72, -1), (58, 6)], .55), ([(33, 14), (45, 23), (45, 6)], .35), ([(20, 8), (40, 0), (33, 14)], .22))], [(p.poly(q, False), p.ink(.9, '#ffffff', .8)) for q in ([(12, -1), (20, 8), (40, 0), (58, 6), (72, -1)], [(20, 8), (33, 14), (45, 6), (58, 14), (58, 6)])]))
    p = sprite('glider', 99, 40); p.c.translate(6, 8)
    for x in (0, 72):
        p.ellipse(x + 8, 17, 9, 9); p.shape('#ffcf5c', 2, lambda x=x: (p.ellipse(x + 11, 20, 8, 8), p.fill('#c97a2b', .8))); p.ellipse(x + 8, 17, 3, 3); p.shape('#5b3b4b', 1.4)
    p.smooth([(0, 0), (43, -4), (88, 0), (90, 7), (78, 13), (43, 15), (10, 13), (-2, 7)])
    p.shape('#6fd0ff', 2.2, lambda: (p.ellipse(43, 14, 50, 9), p.fill('#2f6bc0', .75), p.ellipse(43, -2, 40, 3), p.fill('#ffffff', .75), [(p.poly([(x, 4), (x + 5, 7.5), (x, 11)], False), p.ink(1.8, '#ffffff', .9)) for x in (34, 41, 48)]))
    p = sprite('floor', 244, 140); p.c.translate(4, 6); rng = np.random.default_rng(5)
    b = BIOMES[0]; p.smooth([(0, 0), (60, -2), (120, 1), (180, -2), (236, 0), (236, 70), (236, 132), (120, 134), (0, 132), (0, 70)])
    def rock():
        for k in range(46):
            x, y, r = rng.uniform(0, 236), rng.uniform(6, 140), rng.uniform(12, 25); lit = max(0, 1 - y / 115)
            p.c.save(); p.c.translate(x, y); p.smooth(blob(rng, r, 10, .1, sx=1.25, sy=.85))
            p.shape(mix(b['low'], b['mid'], .25 + .6 * lit), 1.7, lambda: (p.c.rectangle(-40, -40, 80, 80), p.fill(linear(0, -r, 0, r, (0, b['hi'], .75 * lit), (.4, b['mid'], 0), (1, INK, .5))))); p.c.restore()
    p.shape(b['low'], 2.2, rock)
    top = [(-2, 2)] + [(x, -4 + rng.uniform(-1.5, 1.5)) for x in range(10, 236, 18)] + [(238, 2), (236, 9)] + [(x, 7 + (7 * rng.random() if k % 2 else 0)) for k, x in enumerate(range(226, 4, -11))] + [(-2, 9)]
    p.smooth(top); p.shape(b['a2'], 2.2, lambda: (p.smooth([(-6, -9), (244, -9), (242, 2), (200, 1), (160, 3), (120, 1), (80, 3), (40, 1), (-6, 3)]), p.fill(b['a1'])))

def eye(p, x, y, r, px=0, py=0, white='#ffffff'):
    p.ellipse(x, y, r, r * 1.08); p.shape(white, 1.7); p.ellipse(x + px, y + py, r * .52, r * .58); p.fill(INK); p.ellipse(x + px - r * .16, y + py - r * .2, r * .17, r * .17); p.fill('#ffffff')

def foes():
    p = sprite('bat', 44, 40); p.c.translate(22, 20)
    for s in (-1, 1): p.poly([(s * 3, -8), (s * 11, -18), (s * 11, -5)]); p.shape('#7a1140', 2)
    p.smooth([(-11, -6), (0, -12), (11, -6), (12, 5), (5, 12), (0, 14), (-5, 12), (-12, 5)])
    p.shape('#c3224f', 2, lambda: (p.ellipse(4, 8, 13, 10), p.fill('#6d0f3a', .75), p.ellipse(-4, -8, 6, 2, -.3), p.fill('#ff8ca0', .7)))
    for s in (-1, 1): eye(p, s * 5, -1.5, 4, s * -.6, .5, '#ffe873')
    p.c.move_to(-11, -8); p.c.line_to(-2, -4.5); p.c.move_to(11, -8); p.c.line_to(2, -4.5); p.ink(2.2)
    for s in (-1, 1): p.poly([(s * 2, 5), (s * 5, 5), (s * 3.6, 10)]); p.shape('#ffffff', 1)
    p = sprite('wing', 38, 38); p.poly([(2, 12), (14, 3), (34, 2)], False)
    p.c.new_path(); p.c.move_to(2, 11); p.c.curve_to(12, 1, 24, 0, 35, 4); p.c.curve_to(34, 14, 33, 22, 34, 33); p.c.curve_to(29, 26, 26, 26, 23, 32); p.c.curve_to(20, 24, 16, 23, 13, 27); p.c.curve_to(11, 20, 7, 18, 2, 19); p.c.close_path()
    p.shape('#a3154a', 2, lambda: [(p.c.move_to(6, 12), p.c.curve_to(14, 8, 24, 6, 34, 5), p.ink(2, '#ff6a86', .8)), (p.c.move_to(10, 9), p.c.line_to(13, 28), p.ink(1.3, INK, .7)), (p.c.move_to(18, 6), p.c.line_to(23, 32), p.ink(1.3, INK, .7))])
    p = sprite('ghost', 48, 56); p.c.translate(24, 26)
    p.smooth([(-17, 0), (-14, -15), (0, -23), (14, -15), (17, 0), (18, 14), (14, 27), (9, 19), (4, 27), (-1, 19), (-6, 27), (-10, 19), (-15, 26), (-18, 14)])
    p.shape(linear(0, -23, 0, 27, (0, '#ffffff', 1), (.6, '#d9c4ff', 1), (1, '#9f7bea', .75)), 2, lambda: (p.ellipse(9, 4, 13, 22), p.fill('#8b64d8', .3), p.ellipse(-8, -12, 5, 8, .5), p.fill('#ffffff', .8)))
    for s in (-1, 1): p.ellipse(s * 6, -4, 3.4, 5); p.fill('#2c1449')
    for s in (-1, 1): p.ellipse(s * 6 - 1, -6, 1.1, 1.5); p.fill('#8ff4ff')
    p.ellipse(0, 6, 4, 5.4); p.fill('#2c1449'); p.ellipse(0, 9, 2.6, 2); p.fill('#ff7fb0')
    for s in (-1, 1): p.ellipse(s * 11, 2, 2.8, 1.6); p.fill('#ff9df2', .7)
    p = sprite('spider', 60, 46); p.c.translate(30, 22)
    for s in (-1, 1):
        for q, (kx, ky, ex, ey) in enumerate(((13, -14, 24, -2), (17, -8, 27, 8), (16, 0, 24, 17), (11, 6, 15, 21))):
            for w, c in ((4.4, INK), (1.9, '#7a55b8')): p.poly([(s * 6, 0), (s * kx, ky), (s * ex, ey)], False); p.ink(w, c)
    p.ellipse(0, 1, 13, 13); p.shape('#5b3799', 2.1, lambda: (p.ellipse(5, 7, 13, 11), p.fill('#2a1657', .75), p.ellipse(-4, -7, 6, 3, -.4), p.fill('#b79af0', .8), [(p.poly([(-13, y), (0, y + 3), (13, y)], False), p.ink(1.8, '#ffd24a')) for y in (8, 12)]))
    for x, y, r in ((-5, 0, 4.4), (5, 0, 4.4), (-9.4, -5, 2.2), (9.4, -5, 2.2)): p.ellipse(x, y, r, r); p.shape('#ff4d63', 1.3); p.ellipse(x - r * .25, y - r * .3, r * .3, r * .3); p.fill('#ffffff')
    for s in (-1, 1): p.poly([(s * 1.5, 6), (s * 5, 6), (s * 2.6, 11)]); p.shape('#ffffff', 1)
    for mouth in (0, 1):
        p = sprite(('toad', 'toadopen')[mouth], 62, 50); p.c.translate(28, 28)
        for x in (-15, 12): p.ellipse(x, 14, 11, 6); p.shape('#3d7d3f', 2)
        p.smooth([(-23, 4), (-20, -9), (-4, -16), (14, -13), (24, -2), (24, 9), (14, 16), (-12, 17), (-22, 13)])
        p.shape('#66b84c', 2.2, lambda: (p.ellipse(2, 15, 26, 9), p.fill('#e6e59a', .95), p.ellipse(-10, -9, 12, 4, -.4), p.fill('#b4ec7a', .8), [(p.ellipse(x, y, r, r * .8), p.fill('#35713d', .85)) for x, y, r in ((-15, 0, 3), (-9, 6, 2.2), (-6, -4, 2.6), (-17, 8, 2))]))
        for x in (3, 16): p.ellipse(x, -15, 7, 7); p.shape('#66b84c', 2); p.ellipse(x + 1, -15.5, 4.7, 4.7); p.shape('#ffd84a', 1.2); p.ellipse(x + 2.2, -15.5, 1.5, 3.4); p.fill(INK)
        if mouth: p.smooth([(2, -1), (15, -4), (26, -2), (27, 6), (17, 10), (5, 7)]); p.shape('#5a1030', 2)
        else: p.smooth([(0, 1), (9, 5), (18, 4), (25, -1)], False); p.ink(2.2)
    p = sprite('icicle', 26, 58); p.poly([(3, 3), (13, 1), (23, 3), (20, 16), (18, 30), (13, 56), (9, 32), (6, 17)])
    p.shape(linear(3, 0, 23, 0, '#ffffff', '#a8e6ff', '#5a9fdc'), 2, lambda: (p.poly([(8, 3), (11, 3), (12, 40)]), p.fill('#ffffff', .9)))
    p = sprite('fireball', 34, 34); p.ellipse(17, 17, 12, 12); p.shape(radial(15, 15, 13, (0, '#fffbd0', 1), (.45, '#ffc637', 1), (1, '#ff5a1c', 1)), 2.2, color='#7a1208')
    p = sprite('hub', 26, 26); p.ellipse(13, 13, 10, 10); p.shape('#6d6480', 2.2, lambda: (p.ellipse(16, 17, 10, 10), p.fill('#332b45', .8))); p.ellipse(13, 13, 3.6, 3.6); p.shape('#ffb13b', 1.4)
    # Gulp: an old cave serpent, drawn as two jaws so it can snap
    p = sprite('gulptop', 104, 76); p.c.translate(10, 54)
    p.c.move_to(0, 6); p.c.curve_to(-6, -22, 14, -40, 42, -38); p.c.curve_to(64, -36, 86, -24, 90, -8); p.c.curve_to(91, 0, 84, 4, 76, 3); p.c.curve_to(52, 0, 26, 2, 0, 6); p.c.close_path()
    p.shape(linear(0, -40, 0, 6, '#8fd06a', '#3f8a5c', '#235a4e'), 2.6, lambda: (p.ellipse(38, -34, 34, 6, .1), p.fill('#e4ffb0', .55), [(p.ellipse(x, y, 3.6, 2.4), p.fill('#1d4d47', .6)) for x, y in ((12, -20), (20, -28), (10, -9), (22, -13), (30, -21), (56, -27))]))
    p.ellipse(81, -14, 2.4, 1.6, .5); p.fill(INK)
    for x, L in ((82, 17), (70, 11), (59, 9), (48, 8), (37, 7)): p.poly([(x - 4.6, 1), (x + 4, 2), (x - .8, 2 + L)]); p.shape('#fff7dc', 1.8)
    p.ellipse(48, -22, 11, 10); p.shape('#ffdc3d', 2.4, lambda: (p.ellipse(48, -13, 12, 5), p.fill('#ff7a1f', .8))); p.ellipse(51, -21, 2.8, 8); p.fill(INK); p.ellipse(47, -26, 2.2, 1.8); p.fill('#ffffff')
    p.c.move_to(34, -36); p.c.curve_to(46, -34, 56, -30, 62, -23); p.ink(5); 
    for x in (16, 28): p.poly([(x - 7, -32 - x * .15), (x - 9, -46), (x + 6, -37)]); p.shape('#e86a4a', 2)
    p = sprite('gulpjaw', 96, 42); p.c.translate(10, 14)
    p.c.move_to(0, 0); p.c.curve_to(24, 4, 50, 4, 78, -1); p.c.curve_to(84, 4, 78, 13, 66, 17); p.c.curve_to(40, 25, 8, 22, 0, 8); p.c.close_path()
    p.shape('#d6d98a', 2.6, lambda: (p.ellipse(40, 23, 46, 10), p.fill('#7f9a55', .8), p.c.move_to(4, 0), p.c.curve_to(26, 7, 50, 7, 76, 0), p.ink(5, '#a8244e')))
    for x, L in ((74, 12), (62, 8), (51, 7)): p.poly([(x - 4, 3), (x + 4, 2), (x, 2 - L)]); p.shape('#fff7dc', 1.7)

SKINS = [
    # name, coat, shade, light, belly, ear, extra
    ('bun', '#ff8a45', '#d2502f', '#ffc07a', '#ffd9a8', '#ffb39a', None),
    ('snow', '#f4f3ff', '#a9a9d8', '#ffffff', '#ffffff', '#ffb8cc', 'scarf'),
    ('berry', '#ff6f9f', '#c23470', '#ffb4cb', '#ffe0ea', '#ffd1dd', 'seeds'),
    ('mint', '#6fe0b0', '#2b9384', '#c9ffe2', '#e9fff2', '#ffb8cc', 'leaf'),
    ('night', '#4a4378', '#221c46', '#8d84d0', '#6d63a8', '#8ff4ff', 'neon'),
    ('panda', '#fbfaf5', '#b3aec2', '#ffffff', '#ffffff', '#5a4f66', 'mask'),
    ('robo', '#aebccb', '#5f6f88', '#eef6ff', '#d6e2ee', '#ff6b5c', 'bolts'),
    ('gold', '#ffcf3d', '#c97c12', '#fff3a6', '#fff0b0', '#ffe9b8', 'crown'),
]

def bunny(k, skin):
    name, coat, shadec, light, belly, earc, extra = skin
    line = '#8ff4ff' if False else INK
    earfill = '#3a3247' if extra == 'mask' else coat
    # Resting body, facing right, with room above for hats
    p = sprite(f'body{k}', 50, 40); p.c.translate(23, 27)
    p.ellipse(-17, -2, 6.6, 6.4); p.shape(belly if extra != 'neon' else light, 2)
    for x in (-7, 9): p.ellipse(x, 9.6, 7, 3); p.shape(shadec if extra != 'mask' else '#3a3247', 1.8)
    p.smooth([(-16, 3), (-13, -9), (-3, -15.5), (8, -14.5), (17, -8), (20, 1), (17, 8), (6, 10.5), (-9, 10)])
    def shade():
        p.ellipse(3, 14, 24, 8); p.fill(shadec, .85)
        p.ellipse(9, 6.5, 9, 4.6); p.fill(belly, .85)
        p.ellipse(-3, -11.4, 9, 2.7, -.32); p.fill(light, .95)
        if extra == 'seeds':
            for x, y in ((-10, -3), (-4, -7), (-6, 2), (1, -2), (-12, 4)): p.ellipse(x, y, .9, 1.6, .3); p.fill('#fff0a8')
        if extra == 'mask': p.ellipse(10, -4, 11, 6.4, .1); p.fill('#3a3247')
        if extra == 'neon':
            for y in (-6, 0, 5): p.c.move_to(-16, y); p.c.rel_curve_to(6, 2, 8, -3, 13, 0); p.ink(1.3, '#8ff4ff')
        if extra == 'bolts': p.c.move_to(-4, -16); p.c.line_to(-4, 12); p.ink(1.2, shadec); [(p.ellipse(-7, y, 1.2, 1.2), p.fill(shadec)) for y in (-8, -2, 4)]
    p.shape(coat, 2.1, shade)
    p.ellipse(15.5, 3.6, 2.7, 1.5); p.fill('#ff6d72' if extra not in ('neon', 'bolts') else '#8ff4ff', .55)
    p.ellipse(19.6, -2.6, 2, 1.5); p.shape('#ff7f8f' if extra not in ('neon', 'bolts') else '#8ff4ff', 1.1)
    p.c.move_to(12.5, .8); p.c.curve_to(14, 3.4, 17.5, 3.6, 19.2, .4); p.ink(1.5)
    if extra == 'scarf': p.smooth([(-12, 3), (0, 7), (16, 6), (17, 10), (0, 12), (-13, 8)]); p.shape('#e0405a', 1.8); p.poly([(-11, 5), (-20, 10), (-17, 14), (-8, 9)]); p.shape('#e0405a', 1.6)
    # One ear, pivoting at its base
    p = sprite(f'ear{k}', 16, 30); p.c.translate(8, 27)
    if extra == 'bolts':
        p.c.move_to(0, 0); p.c.line_to(0, -18); p.ink(4.4); p.c.move_to(0, 0); p.c.line_to(0, -18); p.ink(1.8, coat); p.ellipse(0, -20, 4, 4); p.shape(earc, 1.8)
    else:
        p.smooth([(-3.4, 1), (-5.4, -11), (-3, -22), (1.5, -24), (5.4, -15), (3.6, 1)])
        p.shape(earfill, 2, lambda: (p.ellipse(.6, -11, 2.3, 8.4, .04), p.fill(earc)))
    # The head at the front of a stretched jump, pointing up
    p = sprite(f'head{k}', 38, 40); p.c.translate(19, 21)
    p.smooth([(-11, 16), (-11.5, 2), (-9.5, -9), (0, -15), (9.5, -9), (11.5, 2), (11, 16)])
    def shade():
        p.ellipse(-4, -9, 5, 3, -.5); p.fill(light, .9); p.c.rectangle(6, -16, 8, 40); p.fill(shadec, .35)
        if extra == 'mask': p.ellipse(0, -3, 12, 5.5); p.fill('#3a3247')
        if extra == 'neon':
            for y in (8, 13): p.c.move_to(-12, y); p.c.line_to(12, y); p.ink(1.3, '#8ff4ff')
    p.shape(coat, 2.1, shade)
    p.paint('#000000'); p.c.save(); p.c.set_operator(cairo.OPERATOR_CLEAR); p.c.rectangle(-19, 15, 38, 6); p.c.fill(); p.c.restore()
    p.ellipse(0, 4.5, 4.2, 5); p.shape('#5a1030', 1.7, lambda: (p.ellipse(0, 9, 3.4, 3), p.fill('#ff7f8f')))
    for s in (-1, 1): p.poly([(s * .2, .6), (s * 2.4, .6), (s * 2.2, 3.4), (s * .2, 3.4)]); p.fill('#ffffff')
    p.ellipse(0, -1.8, 1.9, 1.4); p.fill('#7a2440')
    # The tail end: scrunched feet and a fluffy tail, trailing down
    p = sprite(f'rear{k}', 38, 32); p.c.translate(19, 8)
    for s in (-1, 1): p.ellipse(s * 7, 10, 4.4, 8, s * -.25); p.shape(shadec if extra != 'mask' else '#3a3247', 2)
    p.c.move_to(-11, -8); p.c.curve_to(-12, 6, -7, 11, 0, 11); p.c.curve_to(7, 11, 12, 6, 11, -8); p.c.close_path()
    p.shape(coat, 2.1, lambda: (p.c.rectangle(6, -16, 8, 40), p.fill(shadec, .35), p.c.rectangle(-8.4, -16, 3, 40), p.fill(light, .9)))
    p.paint('#000000'); p.c.save(); p.c.set_operator(cairo.OPERATOR_CLEAR); p.c.rectangle(-19, -8, 38, 5); p.c.fill(); p.c.restore()
    p.ellipse(0, 8, 5, 4.8); p.shape(belly if extra != 'neon' else light, 1.8)
    # The stretchy middle, sampled as a thin slice across the body
    p = sprite(f'skin{k}', 24, 6)
    p.c.rectangle(1, -2, 22, 10); p.fill(INK); p.c.rectangle(2.9, -2, 18.2, 10); p.fill(coat)
    p.c.rectangle(3.6, -2, 3, 10); p.fill(light, .9); p.c.rectangle(17.6, -2, 3.5, 10); p.fill(shadec, .85)
    if extra == 'mask': pass
    if extra == 'crown':
        p = sprite('crown', 24, 18); p.poly([(3, 15), (2, 4), (7.5, 9), (12, 2), (16.5, 9), (22, 4), (21, 15)]); p.shape('#ffe25a', 1.8, lambda: (p.c.rectangle(0, 11, 24, 6), p.fill('#e0902a', .7))); [(p.ellipse(x, 12.6, 1.4, 1.4), p.fill(c)) for x, c in ((7, '#ff4d63'), (12, '#5ad0ff'), (17, '#ff4d63'))]
    if extra == 'leaf':
        p = sprite('leaf', 20, 18); p.c.move_to(10, 17); p.c.line_to(10, 8); p.ink(2.4); [(p.ellipse(10 + s * 4.6, 6, 5.2, 3, s * .5), p.shape('#8be06a', 1.6)) for s in (-1, 1)]

def eyes():
    p = sprite('eye', 16, 16); p.ellipse(8, 8, 5.8, 6.2); p.shape('#ffffff', 1.8)
    p = sprite('pupil', 10, 10); p.ellipse(5, 5, 3, 3.4); p.fill(INK); p.ellipse(4, 3.6, 1.1, 1.1); p.fill('#ffffff')
    p = sprite('blink', 16, 16); p.c.move_to(3, 8); p.c.curve_to(6, 11, 10, 11, 13, 8); p.ink(2.2)
    p = sprite('ouch', 16, 16); p.poly([(4, 4), (11, 8), (4, 12)], False); p.ink(2.4)

def items():
    for name, coat, shadec, light in (('carrot', '#ff8a2b', '#cf4a16', '#ffcb7a'), ('gold', '#ffd43a', '#d18a14', '#fff7b8')):
        p = sprite(name, 26, 34); p.c.translate(13, 14)
        for a in (-.5, .5, 0): p.c.save(); p.c.rotate(a); p.ellipse(0, -8, 2.7, 6.2); p.shape('#6fd158' if name == 'carrot' else '#fff2a0', 1.7); p.c.restore()
        p.smooth([(-7, -2), (0, -5), (7, -2), (6, 6), (1, 17), (-1, 17), (-6, 6)])
        p.shape(coat, 2, lambda: (p.poly([(3, -8), (12, -8), (12, 20), (0, 20)]), p.fill(shadec, .55), p.ellipse(-3, 1, 1.6, 5, .1), p.fill(light), [(p.c.move_to(x, y), p.c.rel_line_to(4, 1), p.ink(1.2, shadec)) for x, y in ((-6, 5), (1, 2), (-3, 10))]))
    p = sprite('bubble', 60, 60, 4); p.ellipse(30, 30, 26, 26)
    p.shape(radial(30, 30, 26, (0, '#8fe4ff', .04), (.72, '#8fe4ff', .12), (1, '#d8f7ff', .62)), 1.8, lambda: (p.c.new_path(), p.c.arc(30, 30, 21, 3.5, 4.5), p.ink(3.4, '#ffffff', .9), p.ellipse(42, 43, 2.4, 2.4), p.fill('#ffffff', .8)), '#e8fbff')
    def orb(name, col, glyph):
        p = sprite(name, 36, 36); p.c.translate(18, 18)
        p.ellipse(0, 0, 15, 15); p.shape(radial(-4, -5, 22, (0, '#ffffff', 1), (.3, mix(col, '#ffffff', .45), 1), (1, col, 1)), 2.2, lambda: (p.c.new_path(), p.c.arc(0, 0, 12, 3.5, 4.6), p.ink(2.2, '#ffffff', .9)))
        glyph(p)
    def shield(p): p.ellipse(0, 0, 7.4, 7.4); p.ink(2.6, '#ffffff'); p.ellipse(-2.5, -3, 1.8, 1.8); p.fill('#ffffff')
    def rocket(p):
        p.poly([(-4.5, 5), (0, 11), (4.5, 5)]); p.shape('#ffd84a', 1.2)
        for s in (-1, 1): p.poly([(s * 3, 0), (s * 7.5, 6), (s * 3, 5)]); p.shape('#5a1030', 1)
        p.smooth([(-4, 5), (-4.6, -3), (0, -10.5), (4.6, -3), (4, 5)]); p.shape('#ffffff', 1.5); p.ellipse(0, -2, 1.9, 1.9); p.fill('#38a5e8')
    def frost(p):
        for k in range(3):
            p.c.save(); p.c.rotate(k * math.pi / 3)
            for w, c in ((4.4, '#245a96'), (2, '#ffffff')):
                p.c.move_to(0, -9); p.c.line_to(0, 9)
                for s in (-1, 1): p.c.move_to(-3, s * 7.6); p.c.line_to(0, s * 4.8); p.c.line_to(3, s * 7.6)
                p.ink(w, c)
            p.c.restore()
    def magnet(p):
        for w, c in ((8.4, INK), (5, '#ff4d63')): p.c.new_path(); p.c.move_to(-5, -6); p.c.line_to(-5, 1); p.c.arc_negative(0, 1, 5, math.pi, 0); p.c.line_to(5, -6); p.c.set_line_cap(cairo.LINE_CAP_BUTT); p.ink(w, c)
        for s in (-1, 1): p.c.rectangle(s * 5 - 2.5, -7, 5, 3.6); p.fill('#ffffff')
    orb('orb3', '#36b6ff', shield); orb('orb4', '#ff5b4a', rocket); orb('orb5', '#59c8ff', frost); orb('orb6', '#ffb52e', magnet)

def fx():
    N = 128
    def raw(name, a, w=32):
        SPRITES[name] = a.astype(np.float32); UNITS[name] = w
    yy, xx = (np.mgrid[0:N, 0:N] + .5) / N * 2 - 1; r = np.hypot(xx, yy)
    white = np.ones((N, N, 3))
    raw('glow', np.dstack([white, np.clip(1 - r, 0, 1) ** 2]))
    raw('dot', np.dstack([white, np.clip((.9 - r) * N / 3, 0, 1)]))
    raw('ring', np.dstack([white, np.clip(1 - np.abs(r - .84) * 9, 0, 1) ** 1.4]))
    raw('star', np.dstack([white, np.clip(np.clip(1 - r, 0, 1) ** 2 * .5 + np.exp(-np.abs(xx * yy) * 260) * np.clip(1 - r, 0, 1) ** 1.5, 0, 1)]))
    rng = np.random.default_rng(3); n = gaussian_filter(rng.normal(size=(N, N)), 9); n /= n.std()
    raw('smoke', np.dstack([white, np.clip((1 - r) * 1.5 + n * .16 - .1, 0, 1) ** 1.3 * np.clip((1 - r) * 5, 0, 1)]))
    raw('white', np.ones((16, 16, 4)), 4)
    p = sprite('chip', 12, 12); p.poly([(2, 3), (8, 1), (11, 6), (7, 11), (2, 9)]); p.shape('#ffffff', 1.5, lambda: (p.c.rectangle(0, 6, 12, 6), p.fill('#8a86a0', .6)))
    p = sprite('petal', 14, 10); p.ellipse(7, 5, 5.6, 3); p.shape('#ffffff', 1.2)
    a = np.ones((8, 32, 4), np.float32); a[..., 3] = np.clip((15 - np.abs(np.arange(32) - 15.5)) / 7, 0, 1); raw('line', a, 8)
    p = sprite('tongue', 16, 6); p.c.rectangle(1, -2, 14, 10); p.fill(INK); p.c.rectangle(3, -2, 10, 10); p.fill('#ff5f86'); p.c.rectangle(4.4, -2, 2.4, 10); p.fill('#ffb3c6')
    p = sprite('scales', 52, 24)
    p.c.rectangle(1, -2, 50, 30); p.fill(INK); p.c.rectangle(3.6, -2, 44.8, 30); p.fill(linear(3, 0, 49, 0, '#9fdc74', '#3f8a5c', '#286553')); p.c.rectangle(38, -2, 10.4, 30); p.fill('#d6d98a')
    for y in (0, 12, 24):
        for x in (10, 20, 30): p.c.new_path(); p.c.arc(x + (5 if y == 12 else 0), y, 5, .1, math.pi - .1); p.ink(1.5, '#1d4d47', .7)
    p.poly([(38, 6), (48, 6)], False); p.ink(1.3, '#7f9a55'); p.poly([(38, 18), (48, 18)], False); p.ink(1.3, '#7f9a55')

def icons():
    W = '#ffffff'
    def icon(name, fn):
        p = sprite('i_' + name, 24, 24); p.c.translate(12, 12); fn(p)
    def stroke(p, *pts, w=3, c=W): p.poly(pts, False); p.ink(w, c)
    icon('play', lambda p: (p.poly([(-5, -8), (8, 0), (-5, 8)]), p.fill(W, keep=True), p.ink(2.5, W)))
    icon('pause', lambda p: [(p.c.rectangle(x, -7, 4.4, 14), p.fill(W, keep=True), p.ink(1.4, W)) for x in (-6.4, 2)])
    icon('back', lambda p: (stroke(p, (8, 0), (-7, 0)), stroke(p, (-1, -6.5), (-7.5, 0), (-1, 6.5))))
    icon('shop', lambda p: (p.smooth([(-8, -2), (8, -2), (6.5, 9), (-6.5, 9)]), p.fill(W), p.c.new_path(), p.c.arc(0, -2, 5, math.pi, 0), p.ink(2.6, W)))
    icon('feats', lambda p: (p.poly([(-6, -8), (6, -8), (5, 0), (0, 4), (-5, 0)]), p.fill(W, keep=True), p.ink(1.6, W), p.ellipse(0, -4, 9, 3.6), p.ink(2, W), stroke(p, (0, 3), (0, 8)), stroke(p, (-4.5, 9), (4.5, 9))))
    def gear(p):
        for k in range(8): p.c.save(); p.c.rotate(k * TAU / 8); p.c.rectangle(-2.2, -10, 4.4, 5); p.fill(W); p.c.restore()
        p.ellipse(0, 0, 5.6, 5.6); p.ink(4, W)
    icon('gear', gear)
    icon('daily', lambda p: (p.c.rectangle(-8, -7, 16, 15), p.ink(2.6, W), p.c.rectangle(-8, -7, 16, 5), p.fill(W), stroke(p, (-4, -10), (-4, -7)), stroke(p, (4, -10), (4, -7)), p.ellipse(0, 3, 2.4, 2.4), p.fill(W)))
    icon('exit', lambda p: (stroke(p, (1, -8), (-7, -8), (-7, 8), (1, 8), w=2.8), stroke(p, (-2, 0), (8, 0)), stroke(p, (4, -4), (8, 0), (4, 4))))
    icon('again', lambda p: (p.c.new_path(), p.c.arc(0, 1, 7, -1.0, 3.9), p.ink(3, W), p.poly([(1, -10), (9, -6), (2, -1)]), p.fill(W)))
    icon('home', lambda p: (p.poly([(-9, 0), (0, -9), (9, 0)]), p.fill(W, keep=True), p.ink(1.6, W), p.c.rectangle(-6, 0, 12, 8), p.fill(W)))
    icon('lock', lambda p: (p.c.rectangle(-6.5, -1, 13, 9.5), p.fill(W, keep=True), p.ink(1.6, W), p.c.new_path(), p.c.arc(0, -2, 4.4, math.pi, 0), p.ink(2.6, W)))
    icon('check', lambda p: stroke(p, (-7, 0), (-2, 6), (8, -6), w=4))
    icon('sound', lambda p: (p.poly([(-8, -3), (-4, -3), (1, -8), (1, 8), (-4, 3), (-8, 3)]), p.fill(W), p.c.new_path(), p.c.arc(1, 0, 5, -.8, .8), p.ink(2.2, W), p.c.new_path(), p.c.arc(1, 0, 9, -.8, .8), p.ink(2.2, W)))
    icon('mute', lambda p: (p.poly([(-8, -3), (-4, -3), (1, -8), (1, 8), (-4, 3), (-8, 3)]), p.fill(W), stroke(p, (4, -4), (10, 4), w=2.4), stroke(p, (10, -4), (4, 4), w=2.4)))
    icon('note', lambda p: (p.ellipse(-5, 6, 3.4, 2.7), p.fill(W), p.ellipse(5, 4, 3.4, 2.7), p.fill(W), stroke(p, (-2.4, 6), (-2.4, -7), (7.6, -9), (7.6, 4), w=2)))
    icon('flag', lambda p: (stroke(p, (-6, 10), (-6, -9), w=2.6), p.poly([(-6, -9), (9, -5), (-6, 1)]), p.fill(W)))

def logo():
    """Hand-lettered title: chunky letters bouncing on a shared baseline, inked and lit from above."""
    p = sprite('logo', 300, 196, 3.4)
    p.c.select_font_face('Lilita One')
    def word(text, x, y, size, lean, grad, drop=5):
        for pas in range(4):
            cx = x
            for k, ch in enumerate(text):
                e = p.c; e.save(); e.set_font_size(size); adv = p.c.text_extents(ch).x_advance
                bob = math.sin(k * 2.2 + len(text)) * size * .045; e.translate(cx + adv / 2, y + bob); e.rotate(lean[k % len(lean)]); e.scale(1, 1 + .07 * math.cos(k * 1.7))
                e.move_to(-adv / 2, 0); e.text_path(ch); path = e.copy_path()
                if pas == 0: e.new_path(); e.translate(0, drop); e.append_path(path); p.ink(size * .24, '#2a0716')
                if pas == 1: p.ink(size * .2, '#2a0716')
                if pas == 2: e.new_path(); e.translate(0, drop * .55); e.append_path(path); p.fill('#8c0f2e')
                if pas == 3:
                    p.fill(grad(size)); e.save(); e.append_path(path); e.clip(); e.new_path()
                    p.ellipse(0, -size * .68, adv * .62, size * .2); p.fill('#ffffff', .34); e.restore()
                e.restore(); cx += adv * .985
    fire = lambda s: linear(0, -s * .75, 0, 2, '#fff07a', '#ff9d2e', '#ff3b3f')
    cream = lambda s: linear(0, -s * .75, 0, 2, '#ffffff', '#ffd9b8')
    word('RUN', 22, 48, 40, (-.08, .04, -.05), cream)
    word('BUN', 16, 118, 69, (-.07, .05, -.04), fire, 6)
    word('BUN', 155, 118, 69, (.05, -.05, .07), fire, 6)
    word('RUN', 192, 168, 40, (.05, -.04, .06), cream)

UNITS = {}
def pack():
    """Shelf-pack every sprite with a gutter and write 'name x y w h pixels-per-unit'."""
    items_ = []
    for name, p in SPRITES.items():
        if isinstance(p, np.ndarray): items_.append((name, p, p.shape[1] / UNITS[name]))
        else: items_.append((name, p.array(), p.scale))
    items_.sort(key=lambda t: -t[1].shape[0])
    N = 2048; G = 6; atlas = np.zeros((N, N, 4), np.float32); x = y = G; shelf = 0; lines = []
    for name, a, scale in items_:
        h, w = a.shape[:2]
        if x + w + G > N: x, y, shelf = G, y + shelf + G, 0
        if y + h + G > N: sys.exit('atlas is full')
        atlas[y:y + h, x:x + w] = a; lines.append(f'{name} {x} {y} {w} {h} {scale:g}')
        x += w + G; shelf = max(shelf, h)
    save('atlas.png', atlas); (OUT / 'atlas.txt').write_text('\n'.join(sorted(lines)) + '\n')
    print('atlas used', y + shelf, 'of', N)

def sheet():
    for i, b in enumerate(BIOMES): ledge(b, i, 0); ledge(b, i, 1)
    specials(); foes(); eyes(); items(); fx(); icons(); logo()
    for k, s in enumerate(SKINS): bunny(k, s)
    save('logo.png', SPRITES.pop('logo').array())
    pack()
    # Random dots the lava shader reads instead of working them out for every pixel.
    Image.fromarray(np.random.default_rng(3).integers(0, 256, (256, 256), dtype=np.uint8)).save(OUT / 'grain.png')

def job(task):
    kind, i = task
    if kind == 'sheet': sheet()
    else: (wall if kind == 'wall' else backdrop)(BIOMES[i], i)

if __name__ == '__main__':
    from multiprocessing import Pool
    only = sys.argv[1:]
    tasks = [('sheet', 0)] if not only or 'atlas' in only else []
    if not only or 'env' in only: tasks += [(k, i) for i in range(len(BIOMES)) for k in ('wall', 'back')]
    with Pool(min(4, len(tasks))) as pool: pool.map(job, tasks, chunksize=1)
