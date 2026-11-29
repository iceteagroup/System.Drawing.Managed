"""Builds the color test fonts of ColorPaintTests and SvgGlyphTests (fontTools 4.69).

    python3 make_color_fonts.py <output directory>

ColrV1Test.ttf: one COLR version 1 glyph per paint feature, at U+E000 + case (see CASES); ColrV1VarTest.ttf: the
variable paints, with a 'wght' axis; SvgTest.ttf: OpenType-SVG glyphs at U+E100 + case (see SVG_CASES).
Units per em 1000, ascender 1000, descender -200; the shapes lie in (0, 0)-(1000, 1000).
"""
import gzip
import sys

from fontTools.colorLib.builder import buildCOLR, buildCPAL
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib.tables import otTables as ot

UPEM = 1000
PALETTE = [  # RGBA 0-1
    (0.90, 0.10, 0.10, 1.0),  # 0 red
    (0.10, 0.60, 0.20, 1.0),  # 1 green
    (0.15, 0.30, 0.90, 1.0),  # 2 blue
    (1.00, 0.80, 0.10, 1.0),  # 3 yellow
    (0.60, 0.20, 0.70, 1.0),  # 4 purple
    (0.10, 0.10, 0.10, 1.0),  # 5 near black
    (0.10, 0.70, 0.80, 0.5),  # 6 translucent cyan
    (1.00, 1.00, 1.00, 1.0),  # 7 white
]
FOREGROUND = 0xFFFF


def rect(pen, x0, y0, x1, y1):
    pen.moveTo((x0, y0)); pen.lineTo((x0, y1)); pen.lineTo((x1, y1)); pen.lineTo((x1, y0)); pen.closePath()


def circle(pen, cx, cy, r):
    k = 0.4142 * r
    pts = [(cx + r, cy), (cx + r, cy + k), (cx + 0.7071 * r, cy + 0.7071 * r), (cx + k, cy + r), (cx, cy + r)]
    pen.moveTo((cx + r, cy))
    for q in range(4):
        def rot(p):
            x, y = p[0] - cx, p[1] - cy
            for _ in range(q):
                x, y = -y, x
            return (cx + x, cy + y)
        pen.qCurveTo(rot((cx + r, cy + k)), rot((cx + 0.7071 * r, cy + 0.7071 * r)))
        pen.qCurveTo(rot((cx + k, cy + r)), rot((cx, cy + r)))
    pen.closePath()


def metrics(glyphs, order):
    # The left side bearing is the xMin of the outline (FreeType shifts a TrueType outline to it).
    result = {}
    for n in order:
        g = glyphs[n]
        g.recalcBounds(None) if hasattr(g, 'recalcBounds') else None
        result[n] = (UPEM, getattr(g, 'xMin', 0) if getattr(g, 'numberOfContours', 0) else 0)
    return result


def shapes():
    g = {}
    pen = TTGlyphPen(None); rect(pen, 50, 50, 950, 950); g['box'] = pen.glyph()
    pen = TTGlyphPen(None); circle(pen, 500, 500, 450); g['disc'] = pen.glyph()
    pen = TTGlyphPen(None); pen.moveTo((300, 300)); pen.lineTo((500, 750)); pen.lineTo((700, 300)); pen.closePath(); g['tri'] = pen.glyph()
    pen = TTGlyphPen(None); circle(pen, 380, 560, 300); g['discL'] = pen.glyph()
    pen = TTGlyphPen(None); circle(pen, 620, 440, 300); g['discR'] = pen.glyph()
    pen = TTGlyphPen(None); circle(pen, 500, 500, 250); g['small'] = pen.glyph()
    pen = TTGlyphPen(None); rect(pen, 0, 0, 0, 0); g['.notdef'] = TTGlyphPen(None).glyph()
    return g


def stop(offset, index, alpha=1.0):
    return {"StopOffset": offset, "PaletteIndex": index, "Alpha": alpha}


def line(extend, *stops):
    return {"Extend": extend, "ColorStop": list(stops)}


def solid(index, alpha=1.0):
    return {"Format": ot.PaintFormat.PaintSolid, "PaletteIndex": index, "Alpha": alpha}


def glyph(name, paint):
    return {"Format": ot.PaintFormat.PaintGlyph, "Paint": paint, "Glyph": name}


def linear(extend, stops, x0, y0, x1, y1, x2, y2):
    return {"Format": ot.PaintFormat.PaintLinearGradient, "ColorLine": line(extend, *stops), "x0": x0, "y0": y0, "x1": x1, "y1": y1, "x2": x2, "y2": y2}


def radial(extend, stops, x0, y0, r0, x1, y1, r1):
    return {"Format": ot.PaintFormat.PaintRadialGradient, "ColorLine": line(extend, *stops), "x0": x0, "y0": y0, "r0": r0, "x1": x1, "y1": y1, "r1": r1}


def sweep(extend, stops, cx, cy, start, end):
    return {"Format": ot.PaintFormat.PaintSweepGradient, "ColorLine": line(extend, *stops), "centerX": cx, "centerY": cy, "startAngle": start, "endAngle": end}


def layers(*paints):
    return {"Format": ot.PaintFormat.PaintColrLayers, "Layers": list(paints)}


def composite(mode, source, backdrop):
    return {"Format": ot.PaintFormat.PaintComposite, "SourcePaint": source, "CompositeMode": mode, "BackdropPaint": backdrop}


RGB3 = [stop(0, 0), stop(0.5, 3), stop(1, 2)]
BACKDROP = glyph('discL', solid(0))
SOURCE = glyph('discR', linear('pad', [stop(0, 2), stop(1, 3)], 320, 440, 920, 440, 320, 1040))

CASES = [
    ("linear pad", glyph('box', linear('pad', RGB3, 200, 200, 800, 800, 800, 200))),
    ("linear repeat", glyph('box', linear('repeat', [stop(0, 0), stop(0.5, 3), stop(1, 2)], 200, 500, 450, 500, 200, 900))),
    ("linear reflect", glyph('box', linear('reflect', [stop(0, 1), stop(1, 7)], 200, 500, 450, 500, 200, 900))),
    ("linear rotated p2", glyph('box', linear('pad', RGB3, 100, 500, 900, 500, 400, 900))),
    ("radial pad", glyph('box', radial('pad', RGB3, 500, 500, 0, 500, 500, 450))),
    ("radial focal", glyph('box', radial('pad', [stop(0, 7), stop(1, 4)], 350, 650, 50, 500, 500, 450))),
    ("radial repeat", glyph('box', radial('repeat', [stop(0, 0), stop(1, 3)], 500, 500, 0, 500, 500, 150))),
    ("sweep pad", glyph('box', sweep('pad', RGB3, 500, 500, 0, 270))),
    ("sweep reflect", glyph('box', sweep('reflect', [stop(0, 2), stop(1, 7)], 500, 500, 45, 135))),
    ("transform", {"Format": ot.PaintFormat.PaintTransform, "Paint": glyph('tri', solid(4)), "Transform": {"xx": 0.8, "yx": 0.3, "xy": -0.3, "yy": 0.8, "dx": 150, "dy": 0}}),
    ("rotate around center", {"Format": ot.PaintFormat.PaintRotateAroundCenter, "Paint": glyph('tri', solid(1)), "angle": 30, "centerX": 500, "centerY": 500}),
    ("skew", {"Format": ot.PaintFormat.PaintSkew, "Paint": glyph('tri', solid(2)), "xSkewAngle": 20, "ySkewAngle": 0}),
    ("scale around center", {"Format": ot.PaintFormat.PaintScaleAroundCenter, "Paint": glyph('tri', solid(0)), "scaleX": 0.6, "scaleY": 1.2, "centerX": 500, "centerY": 500}),
    ("translate", {"Format": ot.PaintFormat.PaintTranslate, "Paint": glyph('tri', solid(3)), "dx": 200, "dy": -150}),
    ("multiply", composite('multiply', SOURCE, BACKDROP)),
    ("screen", composite('screen', SOURCE, BACKDROP)),
    ("src in", composite('src_in', SOURCE, BACKDROP)),
    ("dest out", composite('dest_out', SOURCE, BACKDROP)),
    ("xor", composite('xor', SOURCE, BACKDROP)),
    ("hue", composite('hsl_hue', SOURCE, BACKDROP)),
    ("difference", composite('difference', SOURCE, BACKDROP)),
    ("overlay", composite('overlay', SOURCE, BACKDROP)),
    ("colr glyph", {"Format": ot.PaintFormat.PaintScaleUniformAroundCenter, "Paint": {"Format": ot.PaintFormat.PaintColrGlyph, "Glyph": 'case00'}, "scale": 0.6, "centerX": 500, "centerY": 500}),
    ("foreground", layers(glyph('disc', solid(FOREGROUND)), glyph('small', solid(7)))),
    ("translucent stops", glyph('box', linear('pad', [stop(0, 0, 0.0), stop(1, 2, 1.0)], 100, 500, 900, 500, 100, 900))),
    ("layers", layers(glyph('discL', solid(0, 0.6)), glyph('discR', solid(2, 0.6)), glyph('small', solid(6)))),
    ("radial cone", glyph('box', radial('pad', [stop(0, 1), stop(1, 3)], 250, 500, 50, 700, 500, 200))),
    ("nested clips", glyph('box', glyph('disc', linear('pad', RGB3, 100, 100, 900, 900, 900, 100)))),
]


def build_font(path, family, colr_glyphs, extra_tables=None, cmap_base=0xE000, names=None, svg_docs=None, fvar=None):
    base = shapes()
    order = ['.notdef'] + [n for n in base if n != '.notdef'] + list(names or colr_glyphs.keys())
    glyphs = dict(base)
    for n in order:
        glyphs.setdefault(n, TTGlyphPen(None).glyph())
    fb = FontBuilder(UPEM, isTTF=True)
    fb.setupGlyphOrder(order)
    keys = list(names or colr_glyphs.keys())
    fb.setupCharacterMap({cmap_base + i: n for i, n in enumerate(keys)})
    fb.setupGlyf(glyphs)
    fb.setupHorizontalMetrics(metrics(glyphs, order))
    fb.setupHorizontalHeader(ascent=1000, descent=-200)
    fb.setupNameTable({"familyName": family, "styleName": "Regular"})
    fb.setupOS2(sTypoAscender=1000, sTypoDescender=-200, sTypoLineGap=0, usWinAscent=1000, usWinDescent=200, fsSelection=0x40)
    fb.setupPost()
    if fvar:
        fb.setupFvar(axes=[fvar], instances=[])
    if colr_glyphs:
        fb.font['COLR'] = buildCOLR(colr_glyphs, version=1, glyphMap=fb.font.getReverseGlyphMap(), varStore=extra_tables.get('varStore') if extra_tables else None)
        fb.font['CPAL'] = buildCPAL([PALETTE])
    if svg_docs is not None:
        from fontTools.ttLib import newTable
        svg = newTable('SVG ')
        svg.docList = svg_docs
        fb.font['SVG '] = svg
    fb.save(path)
    return fb.font


SVG_CASES = [
    # (name, document builder(gid), compressed)
    ("linear", lambda g: f'<svg xmlns="http://www.w3.org/2000/svg"><defs><linearGradient id="a" x1="200" y1="-200" x2="800" y2="-800" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#e61a1a"/><stop offset="0.5" stop-color="#ffcc1a"/><stop offset="1" stop-color="#264de6"/></linearGradient></defs><rect id="glyph{g}" x="50" y="-950" width="900" height="900" fill="url(#a)"/></svg>', False),
    ("radial gzip", lambda g: f'<svg xmlns="http://www.w3.org/2000/svg"><defs><radialGradient id="r" cx="500" cy="-500" r="450" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#e61a1a"/><stop offset="0.5" stop-color="#ffcc1a"/><stop offset="1" stop-color="#264de6"/></radialGradient></defs><rect id="glyph{g}" x="50" y="-950" width="900" height="900" fill="url(#r)"/></svg>', True),
    ("current color", lambda g: f'<svg xmlns="http://www.w3.org/2000/svg"><g id="glyph{g}"><circle cx="500" cy="-500" r="450" fill="currentColor"/><circle cx="500" cy="-500" r="250" fill="#fff"/></g></svg>', False),
    ("view box", lambda g: f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><rect id="glyph{g}" x="5" y="-95" width="90" height="90" fill="#1a9933"/></svg>', False),
    # The last two share one document.
    ("use and transform", lambda g: f'<svg xmlns="http://www.w3.org/2000/svg"><defs><path id="t" d="M300,-300 L500,-750 L700,-300 Z"/></defs><use id="glyph{g}" href="#t" fill="#9933b3" transform="rotate(-30 500 -500)"/></svg>', False),
    ("shared document", lambda g: f'<svg xmlns="http://www.w3.org/2000/svg"><circle id="glyph{g}" cx="500" cy="-500" r="300" fill="#e61a1a" fill-opacity="0.6"/></svg>', False),
]


def main(out):
    colr = {f'case{i:02d}': paint for i, (_, paint) in enumerate(CASES)}
    build_font(f'{out}/ColrV1Test.ttf', 'Colr V1 Test', colr)

    # SVG: one document per glyph, the last two glyphs in one document; glyph ids follow the shape glyphs.
    names = [f'svg{i:02d}' for i in range(len(SVG_CASES))]
    first = 1 + len([n for n in shapes() if n != '.notdef'])
    docs = []
    for i, (_, make, compressed) in enumerate(SVG_CASES[:-2]):
        text = make(first + i)
        data = gzip.compress(text.encode(), mtime=0) if compressed else text
        docs.append([data, first + i, first + i])
    a, b = first + len(SVG_CASES) - 2, first + len(SVG_CASES) - 1
    shared = SVG_CASES[-2][1](a).replace('</svg>', '') + SVG_CASES[-1][1](b).split('>', 1)[1]
    docs.append([shared, a, b])
    font = build_font(f'{out}/SvgTest.ttf', 'Svg Test', {}, cmap_base=0xE100, names=names, svg_docs=docs)

    # Variable paints: a wght axis 100-900 (default 400); at wght 900 the solid's alpha drops, the gradient moves,
    # the rotation turns: ColrV1VarTest at an instance equals the static instance fontTools makes.
    from fontTools.varLib.instancer import instantiateVariableFont
    vf = build_var_font(f'{out}/ColrV1VarTest.ttf')
    inst = instantiateVariableFont(vf, {"wght": 900}, inplace=False)
    inst.save(f'{out}/ColrV1VarTest-wght900.ttf')


def build_var_font(path):
    from fontTools.ttLib import TTFont
    from fontTools.varLib import builder as vb
    from fontTools.varLib.varStore import OnlineVarStoreBuilder
    axis = ('wght', 100, 400, 900, 'Weight')
    # Deltas at wght 900 (normalized +1).
    store = OnlineVarStoreBuilder(['wght'])
    store.setSupports([{'wght': (0, 1.0, 1.0)}])
    # A PaintVarSolid (alpha 1 -> 0.25), a PaintVarLinearGradient (x0 +300), a PaintVarRotateAroundCenter (+60 deg).
    # fontTools packs VarIdxes as (outer << 16) | inner; the builder takes the VarIndexBase and a DeltaSetIndexMap.
    a = store.storeDeltas([-12288])            # alpha F2DOT14: -0.75
    g = [store.storeDeltas([d]) for d in (300, 0, 300, 0, 300, 0)]
    r = [store.storeDeltas([d]) for d in (int(60 / 180 * 16384), 0, 0)]
    varStore = store.finish()
    mapping = [a] + g + r  # VarIndex -> VarIdx
    colr = {
        'case00': glyph('box', {"Format": ot.PaintFormat.PaintVarSolid, "PaletteIndex": 0, "Alpha": 1.0, "VarIndexBase": 0}),
        'case01': glyph('box', {"Format": ot.PaintFormat.PaintVarLinearGradient, "ColorLine": {"Extend": "pad", "ColorStop": [dict(stop(0, 0), VarIndexBase=0xFFFFFFFF), dict(stop(1, 2), VarIndexBase=0xFFFFFFFF)]}, "x0": 100, "y0": 500, "x1": 500, "y1": 500, "x2": 100, "y2": 900, "VarIndexBase": 1}),
        'case02': {"Format": ot.PaintFormat.PaintVarRotateAroundCenter, "Paint": glyph('tri', solid(1)), "angle": 0, "centerX": 500, "centerY": 500, "VarIndexBase": 7},
    }
    base_shapes = shapes()
    order = ['.notdef'] + [n for n in base_shapes if n != '.notdef'] + list(colr)
    glyphs = dict(base_shapes)
    for n in order:
        glyphs.setdefault(n, TTGlyphPen(None).glyph())
    fb = FontBuilder(UPEM, isTTF=True)
    fb.setupGlyphOrder(order)
    fb.setupCharacterMap({0xE000 + i: n for i, n in enumerate(colr)})
    fb.setupGlyf(glyphs)
    fb.setupHorizontalMetrics(metrics(glyphs, order))
    fb.setupHorizontalHeader(ascent=1000, descent=-200)
    fb.setupNameTable({"familyName": "Colr V1 Var Test", "styleName": "Regular"})
    fb.setupOS2(sTypoAscender=1000, sTypoDescender=-200, sTypoLineGap=0, usWinAscent=1000, usWinDescent=200)
    fb.setupPost()
    fb.setupFvar(axes=[axis], instances=[])
    fb.font['COLR'] = buildCOLR(colr, version=1, glyphMap=fb.font.getReverseGlyphMap(), varStore=varStore, varIndexMap=vb.buildDeltaSetIndexMap(mapping))
    fb.font['CPAL'] = buildCPAL([PALETTE])
    fb.save(path)
    return TTFont(path)


if __name__ == '__main__':
    main(sys.argv[1] if len(sys.argv) > 1 else '.')
