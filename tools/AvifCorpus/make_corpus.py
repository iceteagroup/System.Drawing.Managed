#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC.
"""Generates the AVIF test corpus of the AV1 decoder (tests/System.Drawing.Engine.Tests/Codecs/Avif/Corpus) and its
references: for each file, the MD5 of every plane decoded by dav1d (through avifdec -c dav1d, y4m output) and the RGBA
image of avifdec (PNG).

Needs avifenc/avifdec (libavif with aom, rav1e, svt and dav1d) and Pillow. Usage: make_corpus.py [output directory]
"""
import hashlib, json, math, os, random, subprocess, sys
from PIL import Image, ImageDraw

out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), '..', '..', 'tests', 'System.Drawing.Engine.Tests', 'Codecs', 'Avif', 'Corpus')
os.makedirs(out, exist_ok=True)
import tempfile
src = tempfile.mkdtemp(prefix='avif-sources-')

def photo(w, h, seed, alpha=False):
    """Smooth gradients, noise, shapes and thin lines: something of every block type."""
    rnd = random.Random(seed)
    img = Image.new('RGBA', (w, h))
    px = img.load()
    for y in range(h):
        for x in range(w):
            r = int(128 + 100 * math.sin(x / 9.0 + seed) * math.cos(y / 13.0))
            g = int(255 * x / max(1, w - 1))
            b = int(255 * y / max(1, h - 1))
            n = rnd.randint(-12, 12)
            a = 255 if not alpha else int(255 * (0.5 + 0.5 * math.sin((x + y) / 11.0)))
            px[x, y] = (max(0, min(255, r + n)), max(0, min(255, g + n)), max(0, min(255, b + n)), a)
    d = ImageDraw.Draw(img)
    for i in range(6):
        x0, y0 = rnd.randint(0, w - 1), rnd.randint(0, h - 1)
        d.ellipse([x0, y0, x0 + rnd.randint(1, max(1, w // 2)), y0 + rnd.randint(1, max(1, h // 2))], fill=(rnd.randint(0, 255), rnd.randint(0, 255), rnd.randint(0, 255), 255 if not alpha else rnd.randint(60, 255)))
    for i in range(8):
        d.line([rnd.randint(0, w), rnd.randint(0, h), rnd.randint(0, w), rnd.randint(0, h)], fill=(0, 0, 0, 255), width=1)
    return img

def screen(w, h):
    """Flat colors and text-like strokes: palette and intra block copy territory."""
    img = Image.new('RGBA', (w, h), (240, 240, 240, 255))
    d = ImageDraw.Draw(img)
    for i in range(0, h, 12):
        d.rectangle([4, i + 2, w - 5, i + 9], outline=(30, 60, 200, 255))
        for x in range(8, w - 8, 7):
            d.line([x, i + 3, x + 3, i + 8], fill=(20, 20, 20, 255))
    return img

sources = {
    'photo': photo(96, 64, 1),
    'odd': photo(77, 53, 2),
    'large': photo(272, 200, 3),
    'alpha': photo(80, 60, 4, alpha=True),
    'screen': screen(96, 72),
    'tiny': photo(1, 1, 5),
    'thin': photo(130, 3, 6),
}
for name, img in sources.items():
    img.save(os.path.join(src, name + '.png'))
# Identical tiles for the grid.
for i in range(4):
    photo(64, 64, 10 + i).save(os.path.join(src, f'tile{i}.png'))

A = '-a'
variants = [
    # name, source, avifenc arguments
    ('aom-420', 'photo', ['-y', '420', '-c', 'aom', '-s', '6', '-q', '60']),
    ('aom-420-s0', 'photo', ['-y', '420', '-c', 'aom', '-s', '0', '-q', '50']),
    ('aom-444', 'photo', ['-c', 'aom', '-y', '444', '-q', '60']),
    ('aom-422', 'photo', ['-c', 'aom', '-y', '422', '-q', '60']),
    ('aom-400', 'photo', ['-c', 'aom', '-y', '400', '-q', '60']),
    ('aom-odd', 'odd', ['-y', '420', '-c', 'aom', '-q', '55']),
    ('aom-large', 'large', ['-y', '420', '-c', 'aom', '-s', '4', '-q', '45']),
    ('aom-10bit', 'photo', ['-y', '420', '-c', 'aom', '-d', '10', '-q', '60']),
    ('aom-12bit', 'photo', ['-c', 'aom', '-d', '12', '-y', '444', '-q', '60']),
    ('aom-limited', 'photo', ['-y', '420', '-c', 'aom', '-r', 'limited', '-q', '60']),
    ('aom-lossless', 'photo', ['-c', 'aom', '-l']),
    ('aom-alpha', 'alpha', ['-y', '420', '-c', 'aom', '-q', '60', '--qalpha', '70']),
    ('aom-tiles', 'large', ['-y', '420', '-c', 'aom', '--tilerowslog2', '1', '--tilecolslog2', '1', '-q', '55']),
    ('aom-qm', 'photo', ['-y', '420', '-c', 'aom', '-q', '50', A, 'enable-qm=1', A, 'qm-min=2', A, 'qm-max=10']),
    ('aom-screen', 'screen', ['-c', 'aom', '-q', '70', A, 'tune-content=screen', A, 'enable-palette=1', A, 'enable-intrabc=1']),
    ('aom-superres', 'large', ['-y', '420', '-c', 'aom', '-q', '55', A, 'superres-mode=fixed', A, 'superres-denominator=13']),
    ('aom-grain', 'photo', ['-y', '420', '-c', 'aom', '-q', '55', A, 'film-grain-test=1']),
    ('aom-grain10', 'photo', ['-y', '420', '-c', 'aom', '-d', '10', '-q', '55', A, 'film-grain-test=10']),
    ('aom-deltaq', 'large', ['-y', '420', '-c', 'aom', '-q', '50', A, 'deltaq-mode=1', A, 'aq-mode=1', A, 'enable-chroma-deltaq=1']),
    ('aom-tiny', 'tiny', ['-y', '420', '-c', 'aom', '-q', '60']),
    ('aom-thin', 'thin', ['-y', '420', '-c', 'aom', '-q', '60']),
    ('aom-rot', 'odd', ['-y', '420', '-c', 'aom', '-q', '60', '--irot', '1', '--imir', '0']),
    ('aom-clap', 'photo', ['-y', '420', '-c', 'aom', '-q', '60', '--crop', '8,4,64,48']),
    ('rav1e-420', 'photo', ['-y', '420', '-c', 'rav1e', '-s', '6', '-q', '60']),
    ('rav1e-444-10', 'odd', ['-c', 'rav1e', '-y', '444', '-d', '10', '-q', '60']),
    ('svt-420', 'large', ['-y', '420', '-c', 'svt', '-q', '55']),
]
golden = {}
for name, source, args in variants:
    path = os.path.join(out, name + '.avif')
    r = subprocess.run(['avifenc', '-j', '1', *args, os.path.join(src, source + '.png'), path], capture_output=True, text=True)
    if r.returncode != 0:
        print('SKIP', name, r.stderr.strip().splitlines()[-1:] if r.stderr else r.stdout.strip().splitlines()[-1:])
        continue
golden_extra = []
grid = os.path.join(out, 'aom-grid.avif')
r = subprocess.run(['avifenc', '-y', '420', '-c', 'aom', '-q', '60', '-g', '2x2'] + [os.path.join(src, f'tile{i}.png') for i in range(4)] + [grid], capture_output=True, text=True)
if r.returncode != 0:
    print('SKIP grid', r.stderr[-300:])

for f in sorted(os.listdir(out)):
    if not f.endswith('.avif'):
        continue
    path = os.path.join(out, f)
    y4m = path[:-5] + '.y4m'
    png = path[:-5] + '.png'
    entry = {}
    r = subprocess.run(['avifdec', '-c', 'dav1d', path, y4m], capture_output=True, text=True)
    if r.returncode == 0:
        data = open(y4m, 'rb').read()
        header, _, rest = data.partition(b'\n')
        frame = rest[rest.index(b'\n') + 1:]
        fields = header.split()
        w = int(next(x for x in fields if x.startswith(b'W'))[1:])
        h = int(next(x for x in fields if x.startswith(b'H'))[1:])
        c = next((x[1:].decode() for x in fields if x.startswith(b'C')), '420jpeg')
        bps = 2 if 'p1' in c else 1
        cw, ch = ((w + 1) // 2, (h + 1) // 2) if c.startswith('420') else ((w + 1) // 2, h) if c.startswith('422') else (0, 0) if c.startswith('mono') else (w, h)
        sizes = [w * h * bps, cw * ch * bps, cw * ch * bps]
        planes, at = [], 0
        for s in sizes:
            planes.append(hashlib.md5(frame[at:at + s]).hexdigest() if s else None)
            at += s
        entry.update(width=w, height=h, format=c, planes=planes)
        os.remove(y4m)
    else:
        entry['dav1d'] = r.stderr.strip()[-200:]
    r = subprocess.run(['avifdec', '-c', 'dav1d', '-d', '8', path, png], capture_output=True, text=True)
    if r.returncode == 0:
        entry['png'] = os.path.basename(png)
    golden[f] = entry
    print(f, entry.get('format'), entry.get('width'), entry.get('height'), os.path.getsize(path))
json.dump(golden, open(os.path.join(out, 'golden.json'), 'w'), indent=1, sort_keys=True)
