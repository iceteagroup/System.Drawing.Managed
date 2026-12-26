#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC.
"""Writes the JPEG XL corpus of tests/System.Drawing.Engine.Tests/Codecs/Jxl: small files encoded by libjxl's cjxl and the
pixels its djxl decodes from them, as <name>.png with the frames of animations one below the other.

Usage: make_corpus.py <directory of cjxl and djxl> <out-dir>      (needs Pillow and NumPy; made with libjxl 0.14)
"""
import os
import subprocess
import sys
import tempfile

import numpy as np
from PIL import Image

tools, out = sys.argv[1:3]
work = tempfile.mkdtemp()


def picture(width, height):
    """A picture with smooth areas, edges and texture, so that the encoder uses blocks of many kinds."""
    y, x = np.mgrid[:height, :width].astype(np.float64)
    random = np.random.RandomState(1)
    wave = 40 * np.sin(x / 9.0) * np.cos(y / 13.0)
    rgb = np.dstack([x * 200 / width + wave + 20, y * 200 / height - wave + 30, 128 + 90 * np.sin((x + y) / 40.0)])
    rgb[height // 3:height // 2, width // 4:width // 2] = [220, 40, 60]
    inside = (x - width * 0.7) ** 2 + (y - height * 0.6) ** 2 < (min(width, height) * 0.2) ** 2
    rgb[inside] = (rgb + random.normal(0, 25, (height, width, 1)))[inside]
    rgb[:12, ::3] = 20
    return np.clip(rgb + 0.5, 0, 255).astype(np.uint8)


def path(name):
    return os.path.join(work, name)


color = picture(150, 110)
Image.fromarray(color).save(path("color.png"))
Image.fromarray(picture(300, 270)).save(path("large.png"))
Image.fromarray(np.dstack([color, np.linspace(0, 255, 150 * 110).reshape(110, 150).astype(np.uint8)])).save(path("alpha.png"))
Image.fromarray(color).convert("L").save(path("gray.png"))
Image.fromarray(color).quantize(40).save(path("palette.png"))
Image.fromarray((color[..., 0].astype(np.uint16) * 257 + np.arange(150, dtype=np.uint16))).save(path("gray16.png"))
Image.fromarray(color).save(path("jpeg444.jpg"), quality=85, subsampling=0)
Image.fromarray(color).save(path("jpeg420.jpg"), quality=70, subsampling=2)
exif = Image.Exif()
exif[0x0112] = 6
exif[0x010F] = "Camera"
Image.fromarray(color).save(path("rotated.jpg"), quality=85, subsampling=1, exif=exif)
frames = [Image.fromarray(np.roll(color[:60, :80], 11 * i, 1)) for i in range(4)]
frames[0].save(path("animation.png"), save_all=True, append_images=frames[1:], duration=[50, 100, 150, 200], loop=3)


def encode(name, source, *options):
    file = os.path.join(out, name + ".jxl")
    subprocess.run([os.path.join(tools, "cjxl"), path(source), file, "--quiet", *options], check=True)
    # Floating point samples, as djxl dithers integers.
    npy = path(name + ".npy")
    subprocess.run([os.path.join(tools, "djxl"), file, npy, "--quiet"], check=True)
    samples = np.load(npy)
    count, height, width, channels = samples.shape
    pixels = (np.clip(samples, 0, 1) * 255 + 0.5).astype(np.uint8).reshape(count * height, width, channels)
    Image.fromarray(pixels[..., 0] if channels == 1 else pixels).save(os.path.join(out, name + ".png"), optimize=True)


encode("lossy", "color.png", "-d", "1")
encode("lossy-fast", "color.png", "-d", "2", "-e", "1")
encode("lossy-slow", "color.png", "-d", "3", "-e", "9")
encode("lossy-large-blocks", "large.png", "-d", "12", "-e", "8", "--resampling=1")
encode("lossy-progressive", "large.png", "-d", "2", "-p")
encode("lossy-center-first", "large.png", "-d", "4", "--group_order=1")
encode("lossy-low-frequency-frame", "large.png", "-d", "4", "--progressive_dc=1")
encode("lossy-filtered", "color.png", "-d", "4", "--epf=3")
encode("lossy-unfiltered", "color.png", "-d", "2", "--epf=0", "--gaborish=0")
encode("lossy-noise", "color.png", "-d", "2", "--photon_noise_iso=6400")
encode("lossy-upsampled-2", "large.png", "-d", "3", "--resampling=2")
encode("lossy-upsampled-8", "large.png", "-d", "1", "--resampling=8")
encode("lossy-alpha", "alpha.png", "-d", "2", "-a", "2", "--ec_resampling=2")
encode("lossy-gray", "gray.png", "-d", "2")
encode("lossy-modular", "color.png", "-d", "2", "-m", "1")
encode("jpeg-444", "jpeg444.jpg")
encode("jpeg-420", "jpeg420.jpg")
encode("jpeg-rotated", "rotated.jpg")
encode("lossless", "color.png", "-d", "0")
encode("lossless-fast", "color.png", "-d", "0", "-e", "1")
encode("lossless-slow", "large.png", "-d", "0", "-e", "9", "-g", "0")
encode("lossless-alpha", "alpha.png", "-d", "0")
encode("lossless-gray16", "gray16.png", "-d", "0")
encode("lossless-palette", "palette.png", "-d", "0")
encode("lossless-progressive", "color.png", "-d", "0", "-R", "1")
encode("animation", "animation.png", "-d", "0")
