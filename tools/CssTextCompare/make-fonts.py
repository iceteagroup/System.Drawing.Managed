# Builds the comparison fonts: subsets of redistributable fonts (and the repository's Liberation Sans, the fallback
# fonts SDM embeds) renamed to unique "Cmp ..." family names, so neither the browsers nor SDM can confuse them with
# installed fonts.
# Usage: python3 make-fonts.py <repo root> <output dir>   (needs fontTools)
import os, sys
from fontTools import subset
from fontTools.ttLib import TTFont

root, out = sys.argv[1], sys.argv[2]
L = '/usr/share/fonts/truetype/'
FONTS = [
    # key, source, family, style name, bold, italic
    ('liberation-r', f'{root}/Resources/LiberationSans-Regular.ttf', 'Cmp Liberation', 'Regular'),
    ('liberation-b', f'{root}/Resources/LiberationSans-Bold.ttf', 'Cmp Liberation', 'Bold'),
    ('sans-r', L + 'liberation/LiberationSans-Regular.ttf', 'Cmp Sans', 'Regular'),
    ('sans-b', L + 'liberation/LiberationSans-Bold.ttf', 'Cmp Sans', 'Bold'),
    ('sans-i', L + 'liberation/LiberationSans-Italic.ttf', 'Cmp Sans', 'Italic'),
    ('sans-bi', L + 'liberation/LiberationSans-BoldItalic.ttf', 'Cmp Sans', 'Bold Italic'),
    ('serif-r', L + 'liberation/LiberationSerif-Regular.ttf', 'Cmp Serif', 'Regular'),
    ('serif-b', L + 'liberation/LiberationSerif-Bold.ttf', 'Cmp Serif', 'Bold'),
    ('serif-i', L + 'liberation/LiberationSerif-Italic.ttf', 'Cmp Serif', 'Italic'),
    ('mono-r', L + 'liberation/LiberationMono-Regular.ttf', 'Cmp Mono', 'Regular'),
    ('mono-b', L + 'liberation/LiberationMono-Bold.ttf', 'Cmp Mono', 'Bold'),
    ('carlito-r', L + 'crosextra/Carlito-Regular.ttf', 'Cmp Carlito', 'Regular'),
    ('carlito-b', L + 'crosextra/Carlito-Bold.ttf', 'Cmp Carlito', 'Bold'),
    ('carlito-i', L + 'crosextra/Carlito-Italic.ttf', 'Cmp Carlito', 'Italic'),
    ('caladea-r', L + 'crosextra/Caladea-Regular.ttf', 'Cmp Caladea', 'Regular'),
    ('dejavu-r', L + 'dejavu/DejaVuSans.ttf', 'Cmp DejaVu', 'Regular'),
    ('cjk-r', L + 'droid/DroidSansFallbackFull.ttf', 'Cmp CJK', 'Regular'),
]
CJK = '日本語のテキストを測定します。漢字とかなが混在する文章です。中文文本测量，包括标点符号！？「」（）、：；東京都渋谷区'
UNICODES = list(range(0x20, 0x7F)) + list(range(0xA0, 0x100)) + list(range(0x2010, 0x2028)) + list(range(0x2030, 0x203B)) \
    + [0x20AC, 0x2122, 0x2212, 0x3000] + [ord(c) for c in CJK]

os.makedirs(out, exist_ok=True)
for key, src, family, style in FONTS:
    opts = subset.Options()
    opts.layout_features = ['*']
    opts.name_IDs = ['*']
    opts.name_languages = ['*']
    opts.notdef_outline = True
    opts.glyph_names = False
    opts.hinting = True
    opts.legacy_kern = True
    opts.prune_unicode_ranges = False
    opts.prune_codepage_ranges = False
    opts.recalc_bounds = False
    opts.recalc_max_context = False
    font = TTFont(src, fontNumber=0)
    s = subset.Subsetter(opts)
    s.populate(unicodes=UNICODES)
    s.subset(font)
    full = family if style == 'Regular' else f'{family} {style}'
    ps = (family + '-' + style).replace(' ', '')
    name = font['name']
    name.names = [n for n in name.names if n.nameID not in (1, 2, 3, 4, 6, 16, 17, 18, 21, 22)]
    for nid, val in ((1, family), (2, style), (3, ps), (4, full), (6, ps)):
        name.setName(val, nid, 3, 1, 0x409)
        name.setName(val, nid, 1, 0, 0)
    font.save(f'{out}/{key}.ttf')
    print(key, os.path.getsize(f'{out}/{key}.ttf'))
