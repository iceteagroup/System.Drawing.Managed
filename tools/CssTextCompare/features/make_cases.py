"""Writes features/cases.json: the text feature cases measured by measure-features.js (Chromium) and compared by
CssTextFeatureTests (SDM's CSS text layout with the matching CssTextOptions).

    python3 make_cases.py
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
FAMILIES = {
    'sans': {'name': 'Cmp Sans', 'file': 'sans-r.ttf'},
    'serif': {'name': 'Cmp Serif', 'file': 'serif-r.ttf'},
    'carlito': {'name': 'Cmp Carlito', 'file': 'carlito-r.ttf'},
    'caladea': {'name': 'Cmp Caladea', 'file': 'caladea-r.ttf'},
    'dejavu': {'name': 'Cmp DejaVu', 'file': 'dejavu-r.ttf'},
    'cjk': {'name': 'Cmp CJK', 'file': 'cjk-r.ttf'},
    'var': {'name': 'Cmp Var', 'file': 'var-r.ttf'},
}

LATIN = 'The quick brown fox jumps over the lazy dog'
PARAGRAPH = 'Typography is the art and technique of arranging type to make written language legible, readable and appealing when displayed.'
SHY = 'Hy­phen­ation in inter­national co­operation is in­com­pre­hen­si­ble'
CJK = '日本語のテキストを折り返す 漢字とかな'
LONG = 'Supercalifragilisticexpialidocious antidisestablishmentarianism'

cases = []


def add(kind, family, size, text, width, style):
    cases.append({'id': f'{kind}-{len(cases)}', 'kind': kind, 'family': family, 'size': size, 'text': text, 'width': width, 'style': style})


for family in ('sans', 'carlito'):
    for ls in ('1px', '2.5px', '-0.5px', '0.1em'):
        add('letter-spacing', family, 16, LATIN, None, {'letter-spacing': ls})
        add('letter-spacing', family, 16, 'office affine fluffy', None, {'letter-spacing': ls})
        add('letter-spacing', family, 16, PARAGRAPH, 180, {'letter-spacing': ls})
    for ws in ('4px', '-1px', '0.5em'):
        add('word-spacing', family, 16, LATIN, None, {'word-spacing': ws})
        add('word-spacing', family, 16, PARAGRAPH, 180, {'word-spacing': ws})
    add('spacing', family, 16, PARAGRAPH, 200, {'letter-spacing': '1px', 'word-spacing': '3px'})

for width in (60, 90, 140):
    add('word-break', 'sans', 16, LONG, width, {'word-break': 'break-all'})
    add('word-break', 'sans', 16, PARAGRAPH, width, {'word-break': 'break-all'})
    add('word-break', 'cjk', 16, CJK, width, {'word-break': 'keep-all'})
    add('word-break', 'cjk', 16, CJK, width, {'word-break': 'break-all'})

for family in ('sans', 'dejavu', 'serif'):
    for width in (50, 70, 100, 150):
        add('hyphens', family, 16, SHY, width, {'hyphens': 'manual'})
        add('hyphens', family, 16, SHY, width, {'hyphens': 'none'})

for family, text, settings in (
        ('carlito', 'office affine fluffy', ('"liga" 0', '"liga" 1', '"dlig" 1')),
        ('carlito', '0123456789 1111', ('"onum" 1', '"pnum" 1', '"tnum" 1')),
        ('caladea', '0123456789 1111', ('"tnum" 1', '"tnum" 0')),
        ('sans', 'x2 H2O', ('"sups" 1', '"subs" 1')),
        ('dejavu', 'office affine', ('"liga" 0', '"salt" 1')),
        ('sans', 'AVAVA To Ty', ('"kern" 0', '"kern" 1'))):
    for f in settings:
        add('features', family, 20, text, None, {'font-feature-settings': f})

for v in ('"wdth" 100', '"wdth" 112.5', '"wdth" 130', '"wdth" 150', '"wdth" 80'):
    add('variations', 'var', 16, LATIN, None, {'font-variation-settings': v})
    add('variations', 'var', 16, PARAGRAPH, 220, {'font-variation-settings': v})

for family in ('sans', 'serif'):
    for width in (150, 230):
        for justify in ('auto', 'inter-word', 'inter-character'):
            add('justify', family, 16, PARAGRAPH, width, {'text-align': 'justify', 'text-justify': justify})
    add('justify', family, 16, PARAGRAPH + '\nShort last line.\nAnother paragraph that wraps over two lines here.', 190, {'text-align': 'justify'})
    add('justify', family, 16, SHY, 90, {'text-align': 'justify', 'hyphens': 'manual'})
    add('justify', family, 16, PARAGRAPH, 200, {'text-align': 'justify', 'letter-spacing': '1px'})
for width in (100, 150):
    add('justify', 'cjk', 16, CJK + CJK, width, {'text-align': 'justify'})
    add('justify', 'cjk', 16, CJK + CJK, width, {'text-align': 'justify', 'text-justify': 'inter-character'})

with open(os.path.join(HERE, 'cases.json'), 'w', encoding='utf-8') as f:
    json.dump({'families': FAMILIES, 'cases': cases}, f, ensure_ascii=False, indent=0)
print(len(cases), 'cases')
