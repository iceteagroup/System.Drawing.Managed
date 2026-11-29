"""Builds the fonts of the text feature cases (fontTools 4.69):

    python3 make_feature_fonts.py

var-r.ttf ("Cmp Var"): Cmp Sans (fonts/sans-r.ttf, ASCII) made variable with a 'wdth' axis 100-130: the wide master
is the regular one stretched 1.3 times horizontally (outlines and advances), so the masters are compatible.
palette-r.ttf ("Cmp Palette"): color glyphs at U+E000 (COLR version 0 layers) and U+E001 (a COLR version 1 gradient),
with three CPAL palettes: 0 (no type), 1 light, 2 dark. palette0-r.ttf ("Cmp Palette V0"): the same layers as a COLR
version 0 table.
"""
import os

from fontTools import subset
from fontTools.colorLib.builder import buildCOLR, buildCPAL
from fontTools.designspaceLib import AxisDescriptor, DesignSpaceDocument, SourceDescriptor
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont
from fontTools.ttLib.tables import otTables as ot
from fontTools import varLib

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.join(HERE, '..', 'fonts', 'sans-r.ttf')
OUT = os.path.join(HERE, 'fonts')


def ascii_subset(path, out):
    font = TTFont(path)
    options = subset.Options()
    options.layout_features = ['*']
    options.name_IDs = ['*']
    options.notdef_outline = True
    s = subset.Subsetter(options)
    s.populate(unicodes=list(range(0x20, 0x7F)) + [0xAD, 0x2010])
    s.subset(font)
    font.save(out)


def stretched(path, out, factor):
    # The stored points scaled in place: the same points and flags in both masters.
    font = TTFont(path)
    glyf, hmtx = font['glyf'], font['hmtx']
    for name in font.getGlyphOrder():
        g = glyf[name]
        if g.isComposite():
            for c in g.components:
                c.x = round(c.x * factor)
        elif g.numberOfContours > 0:
            g.coordinates.scale((factor, 1))
            g.coordinates.toInt()
        adv, lsb = hmtx[name]
        hmtx[name] = (round(adv * factor), round(lsb * factor))
    font.save(out)


def variable():
    tmp = os.path.join(OUT, '_tmp')
    os.makedirs(tmp, exist_ok=True)
    base = os.path.join(tmp, 'base.ttf')
    ascii_subset(SOURCE, base)
    wide = os.path.join(tmp, 'wide.ttf')
    stretched(base, wide, 1.3)
    # The masters keep the same points: the stretched one is drawn with the same quadratic contours.
    for p in (base, wide):
        f = TTFont(p)
        for r in f['name'].names:
            if r.nameID in (1, 4, 16):
                r.string = 'Cmp Var'
            elif r.nameID == 6:
                r.string = 'CmpVar-Regular'
        f.save(p)
    doc = DesignSpaceDocument()
    a = AxisDescriptor()
    a.tag, a.name, a.minimum, a.default, a.maximum = 'wdth', 'Width', 100, 100, 130
    doc.addAxis(a)
    for path, w in ((base, 100), (wide, 130)):
        s = SourceDescriptor()
        s.path = path
        s.location = {'Width': w}
        doc.addSource(s)
    vf, _, _ = varLib.build(doc)
    vf.save(os.path.join(OUT, 'var-r.ttf'))
    for p in (base, wide):
        os.remove(p)
    os.rmdir(tmp)


def rect(pen, x0, y0, x1, y1):
    pen.moveTo((x0, y0)); pen.lineTo((x0, y1)); pen.lineTo((x1, y1)); pen.lineTo((x1, y0)); pen.closePath()


def palette_font(version=1, family='Cmp Palette', file='palette-r.ttf'):
    glyphs = {}
    for name, box in (('.notdef', None), ('left', (50, 0, 450, 700)), ('right', (550, 0, 950, 700)), ('box', (50, 0, 950, 700))):
        pen = TTGlyphPen(None)
        if box:
            rect(pen, *box)
        glyphs[name] = pen.glyph()
    order = ['.notdef', 'left', 'right', 'box', 'layers', 'gradient']
    for n in ('layers', 'gradient'):
        glyphs[n] = TTGlyphPen(None).glyph()
    fb = FontBuilder(1000, isTTF=True)
    fb.setupGlyphOrder(order)
    fb.setupCharacterMap({0xE000: 'layers', 0xE001: 'gradient', 0x41: 'box'})
    fb.setupGlyf(glyphs)
    metrics = {}
    for n in order:
        g = glyphs[n]
        g.recalcBounds(None)
        metrics[n] = (1000, g.xMin if g.numberOfContours else 0)
    fb.setupHorizontalMetrics(metrics)
    fb.setupHorizontalHeader(ascent=800, descent=-200)
    fb.setupNameTable({'familyName': family, 'styleName': 'Regular'})
    fb.setupOS2(sTypoAscender=800, sTypoDescender=-200, sTypoLineGap=0, usWinAscent=800, usWinDescent=200)
    fb.setupPost()
    colr = {
        # Solid layers only: written as version 0 records.
        'layers': {'Format': ot.PaintFormat.PaintColrLayers, 'Layers': [
            {'Format': ot.PaintFormat.PaintGlyph, 'Glyph': 'left', 'Paint': {'Format': ot.PaintFormat.PaintSolid, 'PaletteIndex': 0, 'Alpha': 1}},
            {'Format': ot.PaintFormat.PaintGlyph, 'Glyph': 'right', 'Paint': {'Format': ot.PaintFormat.PaintSolid, 'PaletteIndex': 1, 'Alpha': 1}}]},
        'gradient': {'Format': ot.PaintFormat.PaintGlyph, 'Glyph': 'box', 'Paint': {
            'Format': ot.PaintFormat.PaintLinearGradient,
            'ColorLine': {'Extend': 'pad', 'ColorStop': [{'StopOffset': 0, 'PaletteIndex': 0, 'Alpha': 1}, {'StopOffset': 1, 'PaletteIndex': 1, 'Alpha': 1}]},
            'x0': 50, 'y0': 350, 'x1': 950, 'y1': 350, 'x2': 50, 'y2': 1050}},
    }
    if version == 0:
        # Version 0: the layers only (U+E001 is a plain box).
        colr = {'layers': [('left', 0), ('right', 1)]}
    fb.font['COLR'] = buildCOLR(colr, version=version, glyphMap=fb.font.getReverseGlyphMap())
    palettes = [
        [(0.9, 0.1, 0.1, 1), (0.1, 0.3, 0.9, 1)],  # 0: red, blue
        [(1.0, 0.8, 0.1, 1), (0.1, 0.6, 0.2, 1)],  # 1 (light): yellow, green
        [(0.6, 0.2, 0.7, 1), (0.95, 0.95, 0.95, 1)],  # 2 (dark): purple, near white
    ]
    fb.font['CPAL'] = buildCPAL(palettes, paletteTypes=[0, 1, 2])
    fb.save(os.path.join(OUT, file))


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    variable()
    palette_font()
    palette_font(0, 'Cmp Palette V0', 'palette0-r.ttf')
