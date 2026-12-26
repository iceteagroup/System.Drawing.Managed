#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC.
"""Writes the JPEG 2000 corpus of tests/System.Drawing.Engine.Tests/Codecs/Jpeg2000: small files encoded by OpenJPEG
(through Pillow) and the pixels OpenJPEG decodes from them, as <name>.png.

Usage: make_corpus.py <out-dir>      (needs Pillow with JPEG 2000 support, and NumPy)
"""
import os
import sys

import numpy as np
from PIL import Image

out = sys.argv[1]
W, H = 61, 47
y, x = np.mgrid[:H, :W]
rgb = np.dstack([x * 255 // (W - 1), y * 255 // (H - 1), (x * 7 + y * 13) % 256]).astype(np.uint8)
rgb[10:25, 15:40] = [200, 40, 90]
alpha = (255 - x * 255 // (W - 1)).astype(np.uint8)
color = Image.fromarray(rgb)
rgba = Image.fromarray(np.dstack([rgb, alpha]))
gray16 = Image.fromarray(((x + y * W) * 65535 // (W * H - 1)).astype(np.uint16))


def save(name, image, **options):
    file = os.path.join(out, name)
    image.save(file, **options)
    decoded = Image.open(file)
    if decoded.mode.startswith("I"):
        # 16 bits to 8, rounded.
        decoded = Image.fromarray(((np.asarray(decoded).astype(np.uint32) * 255 + 32767) // 65535).astype(np.uint8))
    decoded.convert("RGBA" if "A" in decoded.mode else "RGB").save(file + ".png", optimize=True)


save("reversible.jp2", color, irreversible=False)
save("codestream.j2k", color, irreversible=False)
save("irreversible.jp2", color, irreversible=True, quality_mode="rates", quality_layers=[8])
save("tiles.jp2", color, tile_size=(32, 32), progression="RPCL", offset=(5, 3), tile_offset=(2, 1))
save("precincts.j2k", color, num_resolutions=3, codeblock_size=(16, 32), precinct_size=(32, 32), progression="CPRL")
save("alpha.jp2", rgba)
save("gray.jp2", color.convert("L"))
save("gray-alpha.jp2", rgba.convert("LA"))
save("gray16.jp2", gray16)
save("ycc.jp2", color.convert("YCbCr"))
