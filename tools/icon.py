"""Builds the app icon from the game's own rabbit: python3 tools/icon.py (run tools/art.py first)."""
import pathlib
from PIL import Image, ImageChops, ImageDraw, ImageFilter

root = pathlib.Path(__file__).parent.parent
atlas = Image.open(root / 'assets/gfx/atlas.png').convert('RGBA')
sprites = {n: tuple(map(float, r)) for n, *r in (l.split() for l in (root / 'assets/gfx/atlas.txt').read_text().splitlines())}
N, ZOOM = 1024, 15.4
icon = Image.new('RGBA', (N, N))

# A night-blue shaft with lava lighting it from below.
for y in range(N):
    t = y / N
    glow = max(0, t - .5) * 2
    ImageDraw.Draw(icon).line([(0, y), (N, y)], fill=(int(38 + 190 * glow ** 1.6), int(48 + 30 * glow), int(120 - 40 * glow), 255))
halo = Image.new('RGBA', (N, N), (255, 214, 130, 0)); mask = Image.new('L', (N, N))
ImageDraw.Draw(mask).ellipse((200, 180, 824, 860), fill=120); halo.putalpha(mask.filter(ImageFilter.GaussianBlur(110)))
icon.alpha_composite(halo)

def put(name, x, y, ax, ay, turn=0.0, size=1.0):
    sx, sy, w, h, per = sprites[name]
    s = atlas.crop((int(sx), int(sy), int(sx + w), int(sy + h)))
    k = ZOOM * size / per
    s = s.resize((round(w * k), round(h * k)), Image.LANCZOS)
    big = Image.new('RGBA', (N, N)); px, py = 490 + x * ZOOM, 775 + y * ZOOM
    big.paste(s, (round(px - ax * s.width), round(py - ay * s.height)))
    icon.alpha_composite(big.rotate(-turn, Image.BICUBIC, center=(px, py)))

put('ledge0a' if 'ledge0a' in sprites else next(n for n in sprites if n.startswith('ledge')), 1, 0, .5, 9 / 38)
put('ear0', -2, -24, .5, .9, -20); put('ear0', 5, -24, .5, .9, 6)
put('body0', 0, 0, .46, 37.6 / 40)
for i, x in enumerate((8.5, 16.5)):
    put('eye', x, -16.5, .5, .5, 0, .95 - i * .1); put('pupil', x + 1.5, -16.5, .5, .5, 0, .95)

round_ = Image.new('L', (N, N)); ImageDraw.Draw(round_).rounded_rectangle((16, 16, N - 16, N - 16), 220, fill=255)
icon.putalpha(ImageChops.multiply(icon.getchannel('A'), round_))
ImageDraw.Draw(icon).rounded_rectangle((16, 16, N - 16, N - 16), 220, outline=(28, 14, 40, 255), width=26)
icon.resize((256, 256), Image.LANCZOS).save(root / 'assets/icon.png', optimize=True)
icon.resize((256, 256), Image.LANCZOS).save(root / 'packaging/bunrun.ico', sizes=[(s, s) for s in (16, 24, 32, 48, 64, 128, 256)])
