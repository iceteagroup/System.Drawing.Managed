#!/usr/bin/env python3
# Copyright (c) Ice Tea Group LLC.
"""Builds the ICC color management test corpus of tests/System.Drawing.Engine.Tests/Icc/Corpus.

The profiles are built here with LittleCMS (the system liblcms2, through ctypes), so the corpus holds no third-party
profiles: matrix and curves profiles (gamma, parametric and table curves, version 2 and 4), table profiles (lut8Type,
lut16Type and lutAtoBType A2B0 tables, Lab and XYZ connection spaces) and gray profiles (XYZ and Lab connection
spaces). The references are the conversions of LittleCMS 2.19 (Pillow ImageCms) to its sRGB profile with the default,
perceptual, intent, unoptimized:

  samples.png            128 x 64 RGB: the 16 x 16 x 16 grid of 0, 17, ..., 255, then 4096 random colors
  gray.png               256 x 1 gray: 0 to 255
  <name>.icc             the profile
  <name>.png             the reference: the samples (or the gray ramp) converted to sRGB

It also writes the images of tests/System.Drawing.WinForms.Tests/ColorManagement, which embed some of the profiles
(PNG, TIFF, WebP, JPEG) or CICP colors (AVIF), with their references (<name>.expected.png, LittleCMS as above):

  p3.png, p3.tif, p3.webp  the samples with the Display P3 like profile
  p3-alpha.png             the same with alpha (kept)
  lut.png                  the samples with the lutAtoBType profile
  gray.png                 a gray ramp with the gamma 1.8 gray profile
  palette.png              an indexed image with the Display P3 like profile (its palette is converted)
  gamma.png                the samples with gAMA 1.0 (linear) and no profile
  p3.avif                  the samples, lossless, CICP 12/13/0 (Display P3 primaries, sRGB curve)
  p3.heic                  the samples, CICP 12/13/6 (checked against the transform: HEVC is lossy)
  p3.jpg, p3-small.jpg     JPEG files (1024 x 768, read into a pooled array, and the samples) with the Display P3 like
                           profile (checked against the transform: JPEG decoders differ)

Requires: Pillow (with LittleCMS), numpy, avifenc, heif-enc and liblcms2.so.2. Run: python3 tools/IccCorpus/make_profiles.py
"""

import ctypes as C
import io
import math
import os
import random

import numpy as np
from PIL import Image, ImageCms

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "tests", "System.Drawing.Engine.Tests", "Icc", "Corpus")
IMAGES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "tests", "System.Drawing.WinForms.Tests", "ColorManagement")

lcms = C.CDLL("liblcms2.so.2")


class XyY(C.Structure):
    _fields_ = [("x", C.c_double), ("y", C.c_double), ("Y", C.c_double)]


class XyYTriple(C.Structure):
    _fields_ = [("r", XyY), ("g", XyY), ("b", XyY)]


class Xyz(C.Structure):
    _fields_ = [("X", C.c_double), ("Y", C.c_double), ("Z", C.c_double)]


def sig(s):
    return int.from_bytes(s.encode("ascii"), "big")


V = C.c_void_p
lcms.cmsBuildGamma.restype = V
lcms.cmsBuildGamma.argtypes = [V, C.c_double]
lcms.cmsBuildParametricToneCurve.restype = V
lcms.cmsBuildParametricToneCurve.argtypes = [V, C.c_int, C.POINTER(C.c_double)]
lcms.cmsBuildTabulatedToneCurve16.restype = V
lcms.cmsBuildTabulatedToneCurve16.argtypes = [V, C.c_uint, C.POINTER(C.c_uint16)]
lcms.cmsCreateRGBProfile.restype = V
lcms.cmsCreateRGBProfile.argtypes = [C.POINTER(XyY), C.POINTER(XyYTriple), C.POINTER(V)]
lcms.cmsCreateGrayProfile.restype = V
lcms.cmsCreateGrayProfile.argtypes = [C.POINTER(XyY), V]
lcms.cmsCreateProfilePlaceholder.restype = V
lcms.cmsCreateProfilePlaceholder.argtypes = [V]
lcms.cmsSetProfileVersion.argtypes = [V, C.c_double]
lcms.cmsSetDeviceClass.argtypes = [V, C.c_uint32]
lcms.cmsSetColorSpace.argtypes = [V, C.c_uint32]
lcms.cmsSetPCS.argtypes = [V, C.c_uint32]
lcms.cmsWriteTag.argtypes = [V, C.c_uint32, V]
lcms.cmsWriteTag.restype = C.c_int
lcms.cmsSaveProfileToFile.argtypes = [V, C.c_char_p]
lcms.cmsSaveProfileToFile.restype = C.c_int
lcms.cmsCloseProfile.argtypes = [V]
lcms.cmsMLUalloc.restype = V
lcms.cmsMLUalloc.argtypes = [V, C.c_uint]
lcms.cmsMLUsetASCII.argtypes = [V, C.c_char_p, C.c_char_p, C.c_char_p]
lcms.cmsPipelineAlloc.restype = V
lcms.cmsPipelineAlloc.argtypes = [V, C.c_uint, C.c_uint]
lcms.cmsPipelineInsertStage.argtypes = [V, C.c_int, V]
lcms.cmsPipelineInsertStage.restype = C.c_int
lcms.cmsPipelineSetSaveAs8bitsFlag.argtypes = [V, C.c_int]
lcms.cmsStageAllocToneCurves.restype = V
lcms.cmsStageAllocToneCurves.argtypes = [V, C.c_uint, C.POINTER(V)]
lcms.cmsStageAllocCLut16bit.restype = V
lcms.cmsStageAllocCLut16bit.argtypes = [V, C.c_uint, C.c_uint, C.c_uint, C.POINTER(C.c_uint16)]
lcms.cmsStageAllocMatrix.restype = V
lcms.cmsStageAllocMatrix.argtypes = [V, C.c_uint, C.c_uint, C.POINTER(C.c_double), C.POINTER(C.c_double)]
SAMPLER = C.CFUNCTYPE(C.c_int, C.POINTER(C.c_uint16), C.POINTER(C.c_uint16), V)
lcms.cmsStageSampleCLut16bit.argtypes = [V, SAMPLER, V, C.c_uint32]
lcms.cmsStageSampleCLut16bit.restype = C.c_int

D65 = (0.3127, 0.3290)
D50_XYZ = (0.9642, 1.0, 0.8249)


def gamma(g):
    return lcms.cmsBuildGamma(None, g)


def para(kind, *p):
    """A parametricCurveType curve of ICC function type `kind` (0 to 4; LittleCMS numbers them 1 to 5). LittleCMS gives
    0 where a X + b is 0 (ICC.1 gives c, or e), so the curves here keep away from that point."""
    curve = lcms.cmsBuildParametricToneCurve(None, kind + 1, (C.c_double * 10)(*p))
    assert curve, kind
    return curve


def table(fn, n):
    values = (C.c_uint16 * n)(*[max(0, min(65535, round(fn(i / (n - 1)) * 65535))) for i in range(n)])
    return lcms.cmsBuildTabulatedToneCurve16(None, n, values)


SRGB_CURVE = (3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045)
BT709_CURVE = (3, 1 / 0.45, 1 / 1.099, 0.099 / 1.099, 1 / 4.5, 0.081)


def describe(h, text):
    mlu = lcms.cmsMLUalloc(None, 1)
    lcms.cmsMLUsetASCII(mlu, b"en", b"US", text.encode())
    lcms.cmsWriteTag(h, sig("desc"), mlu)
    copyright_ = lcms.cmsMLUalloc(None, 1)
    lcms.cmsMLUsetASCII(copyright_, b"en", b"US", b"No copyright, use freely")
    lcms.cmsWriteTag(h, sig("cprt"), copyright_)


def save(h, name, text, version):
    assert h, name
    lcms.cmsSetProfileVersion(h, version)
    describe(h, text)
    path = os.path.join(OUT, name + ".icc")
    assert lcms.cmsSaveProfileToFile(h, path.encode())
    lcms.cmsCloseProfile(h)
    return path


def rgb_profile(name, text, primaries, curves, version, white=D65):
    wp = XyY(white[0], white[1], 1.0)
    tri = XyYTriple(XyY(*primaries[0], 1.0), XyY(*primaries[1], 1.0), XyY(*primaries[2], 1.0))
    h = lcms.cmsCreateRGBProfile(C.byref(wp), C.byref(tri), (V * 3)(*curves))
    return h


# The device to PCS function of the table profiles: gamma 2.2 RGB with the Adobe RGB (1998) primaries, then in CIELAB
# chroma times 0.85 and hue plus 12 degrees (not a matrix transform).
ADOBE = ((0.64, 0.33), (0.21, 0.71), (0.15, 0.06))


def rgb_to_xyz_matrix(primaries, white):
    cols = []
    for x, y in primaries:
        cols.append((x / y, 1.0, (1 - x - y) / y))
    p = np.array(cols).T
    w = np.array([white[0] / white[1], 1.0, (1 - white[0] - white[1]) / white[1]])
    s = np.linalg.solve(p, w)
    m = p * s
    bradford = np.array([[0.8951, 0.2664, -0.1614], [-0.7502, 1.7135, 0.0367], [0.0389, -0.0685, 1.0296]])
    cs, cd = bradford @ w, bradford @ np.array(D50_XYZ)
    adapt = np.linalg.inv(bradford) @ np.diag(cd / cs) @ bradford
    return adapt @ m


ADOBE_M = rgb_to_xyz_matrix(ADOBE, D65)


def f_lab(t):
    return t ** (1 / 3) if t > (6 / 29) ** 3 else t / (3 * (6 / 29) ** 2) + 4 / 29


def xyz_to_lab(xyz):
    fx, fy, fz = (f_lab(max(v, 0) / w) for v, w in zip(xyz, D50_XYZ))
    return 116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz)


def lab_to_xyz(l, a, b):
    fy = (l + 16) / 116
    fx, fz = fy + a / 500, fy - b / 200

    def g(t):
        return t ** 3 if t > 6 / 29 else 3 * (6 / 29) ** 2 * (t - 4 / 29)

    return tuple(w * g(t) for w, t in zip(D50_XYZ, (fx, fy, fz)))


def device_to_lab(r, g, b, black_l=0.0):
    lin = np.array([r, g, b]) ** 2.2
    l, a, bb = xyz_to_lab(ADOBE_M @ lin)
    chroma, hue = math.hypot(a, bb) * 0.85, math.atan2(bb, a) + math.radians(12)
    l = black_l + l * (100 - black_l) / 100
    return l, chroma * math.cos(hue), chroma * math.sin(hue)


def clip16(v):
    return max(0, min(65535, round(v)))


def encode_pcs(lab, pcs, encoding):
    if pcs == "Lab ":
        l, a, b = lab
        if encoding == "v2":
            return clip16(l * 65280 / 100), clip16((a + 128) * 256), clip16((b + 128) * 256)
        return clip16(l * 65535 / 100), clip16((a + 128) * 257), clip16((b + 128) * 257)
    x, y, z = lab_to_xyz(*lab)
    return clip16(x * 32768), clip16(y * 32768), clip16(z * 32768)


def lut_profile(name, text, kind, pcs, version, grid=17, a_curve=None, black_l=0.0, gray=False):
    """A table profile: A2B0 of `kind` (mft1, mft2 or mAB). The CLUT holds the device to PCS function, undoing the A
    curve applied before it (so the table is smooth); mAB adds M curves and a matrix (the identity, with a slight
    offset compensated in the CLUT) to exercise every element."""
    h = lcms.cmsCreateProfilePlaceholder(None)
    lcms.cmsSetDeviceClass(h, sig("mntr"))
    lcms.cmsSetColorSpace(h, sig("GRAY" if gray else "RGB "))
    lcms.cmsSetPCS(h, sig(pcs))
    wp = Xyz(*D50_XYZ)
    lcms.cmsWriteTag(h, sig("wtpt"), C.byref(wp))
    channels = 1 if gray else 3
    lut = lcms.cmsPipelineAlloc(None, channels, 3)
    a_fn = a_curve or (lambda v: v)
    a_inv = {None: (lambda v: v)}.get(a_curve, None)
    if a_curve is not None:
        # The A curve is v ** 0.8: the CLUT gets v ** 1.25.
        a_inv = lambda v: v ** 1.25
    curves_a = (V * channels)(*[table(a_fn, 256) for _ in range(channels)])
    lcms.cmsPipelineInsertStage(lut, 1, lcms.cmsStageAllocToneCurves(None, channels, curves_a))
    clut = lcms.cmsStageAllocCLut16bit(None, grid, channels, 3, None)
    encoding = "v2" if kind == "mft2" else "v4"
    use_m = kind == "mAB"
    # mAB: M curves v ** 0.5 (undone in the CLUT) and a matrix that scales by 0.9 and adds 0.05 (undone in the CLUT).
    m_inv = (lambda v: v * v) if use_m else (lambda v: v)

    def sampler(inp, out, _):
        dev = [a_inv(inp[i] / 65535) for i in range(channels)]
        if gray:
            lab = (black_l + (100 - black_l) * xyz_to_lab((0, dev[0] ** 2.2, 0))[0] / 100, 0.0, 0.0)
        else:
            lab = device_to_lab(*dev, black_l=black_l)
        enc = encode_pcs(lab, pcs, encoding)
        for i in range(3):
            v = enc[i] / 65535
            if use_m:
                v = (v - 0.05) / 0.9
                v = m_inv(max(0.0, min(1.0, v)))
            out[i] = clip16(v * 65535)
        return 1

    cb = SAMPLER(sampler)
    assert lcms.cmsStageSampleCLut16bit(clut, cb, None, 0)
    lcms.cmsPipelineInsertStage(lut, 1, clut)
    if use_m:
        curves_m = (V * 3)(*[table(lambda v: v ** 0.5, 1024) for _ in range(3)])
        lcms.cmsPipelineInsertStage(lut, 1, lcms.cmsStageAllocToneCurves(None, 3, curves_m))
        matrix = (C.c_double * 9)(0.9, 0, 0, 0, 0.9, 0, 0, 0, 0.9)
        offset = (C.c_double * 3)(0.05, 0.05, 0.05)
        lcms.cmsPipelineInsertStage(lut, 1, lcms.cmsStageAllocMatrix(None, 3, 3, matrix, offset))
    curves_b = (V * 3)(*[gamma(1.0) for _ in range(3)])
    lcms.cmsPipelineInsertStage(lut, 1, lcms.cmsStageAllocToneCurves(None, 3, curves_b))
    if kind == "mft1":
        lcms.cmsPipelineSetSaveAs8bitsFlag(lut, 1)
    assert lcms.cmsWriteTag(h, sig("A2B0"), lut)
    return save(h, name, text, version)


def samples():
    rng = random.Random(1234)
    px = []
    for r in range(16):
        for g in range(16):
            for b in range(16):
                px.append((r * 17, g * 17, b * 17))
    for _ in range(4096):
        px.append((rng.randrange(256), rng.randrange(256), rng.randrange(256)))
    im = Image.new("RGB", (128, 64))
    im.putdata(px)
    return im


def reference(path, image):
    src = ImageCms.ImageCmsProfile(path)
    dst = ImageCms.createProfile("sRGB")
    # Unoptimized: the exact transform (the optimized 8-bit transforms of LittleCMS approximate it with prelinearized
    # grids and force white to white).
    return ImageCms.profileToProfile(image, src, dst, outputMode="RGB", flags=ImageCms.Flags.NOOPTIMIZE)


def main():
    os.makedirs(OUT, exist_ok=True)
    rgb = samples()
    rgb.save(os.path.join(OUT, "samples.png"))
    gray = Image.new("L", (256, 1))
    gray.putdata(list(range(256)))
    gray.save(os.path.join(OUT, "gray.png"))

    p3 = ((0.680, 0.320), (0.265, 0.690), (0.150, 0.060))
    bt2020 = ((0.708, 0.292), (0.170, 0.797), (0.131, 0.046))
    prophoto = ((0.7347, 0.2653), (0.1596, 0.8404), (0.0366, 0.0001))
    wide = ((0.7347, 0.2653), (0.1152, 0.8264), (0.1566, 0.0177))
    d50 = (0.3457, 0.3585)
    rgb_cases = [
        ("adobe-v2-gamma", "Adobe RGB like, gamma 2.2, v2", rgb_profile(None, None, ADOBE, [gamma(2.19921875)] * 3, 2), 2.1),
        ("linear-v4-gamma1", "Linear sRGB primaries, para type 0 gamma 1", rgb_profile(None, None, ((0.64, 0.33), (0.30, 0.60), (0.15, 0.06)), [para(0, 1.0)] * 3, 4), 4.3),
        ("p3-v4-para", "Display P3 like, sRGB curve, v4", rgb_profile(None, None, p3, [para(*SRGB_CURVE)] * 3, 4), 4.3),
        ("bt2020-v4-para", "BT.2020 like, BT.709 curve, v4", rgb_profile(None, None, bt2020, [para(*BT709_CURVE)] * 3, 4), 4.3),
        ("prophoto-v4-para3", "ProPhoto like, D50, parametric type 3", rgb_profile(None, None, prophoto, [para(3, 1.8, 1.0, 0.0, 1 / 16, 1 / 32)] * 3, 4, d50), 4.3),
        ("wide-v2-table", "Wide gamut, table curves (1024), v2", rgb_profile(None, None, wide, [table(lambda v: v ** 2.4, 1024), table(lambda v: v ** 1.8, 1024), table(lambda v: v ** 2.2, 1024)], 2), 2.1),
        ("para-v4", "Parametric types 0, 1, 2 and 4", rgb_profile(None, None, ADOBE, [para(1, 2.2, 1.05, -0.05), para(2, 2.0, 0.95, 0.05, 0.03), para(4, 2.4, 0.9, 0.05, 0.5, 0.04, 0.01, 0.02)], 4), 4.3),
        ("black-v4", "Matrix with a lifted black (compensated)", rgb_profile(None, None, ADOBE, [para(4, 2.2, 0.98, 0.02, 0.0, 0.0, 0.02, 0.02)] * 3, 4), 4.3),
    ]
    for name, text, h, version in rgb_cases:
        path = save(h, name, text, version)
        reference(path, rgb).save(os.path.join(OUT, name + ".png"))

    lut_cases = [
        ("lut16-lab-v2", "lut16Type A2B0, Lab, v2", "mft2", "Lab ", 2.1, dict(a_curve=lambda v: v ** 0.8)),
        ("lut16-xyz-v2", "lut16Type A2B0, XYZ, v2", "mft2", "XYZ ", 2.1, dict(grid=9)),
        ("lut8-lab-v2", "lut8Type A2B0, Lab, v2", "mft1", "Lab ", 2.1, dict()),
        ("mab-lab-v4", "lutAtoBType A2B0, Lab, v4", "mAB", "Lab ", 4.3, dict(a_curve=lambda v: v ** 0.8)),
        ("mab-xyz-v4", "lutAtoBType A2B0, XYZ, v4", "mAB", "XYZ ", 4.3, dict(grid=13)),
        ("mab-black-v4", "lutAtoBType A2B0, perceptual black, v4", "mAB", "Lab ", 4.3, dict(black_l=3.1373)),
        ("lut16-black-v2", "lut16Type A2B0, lifted black, v2", "mft2", "Lab ", 2.1, dict(black_l=6.0)),
    ]
    for name, text, kind, pcs, version, kw in lut_cases:
        path = lut_profile(name, text, kind, pcs, version, **kw)
        reference(path, rgb).save(os.path.join(OUT, name + ".png"))

    gray_cases = [
        ("gray-v2-gamma", "Gray, gamma 1.8, v2", lcms.cmsCreateGrayProfile(C.byref(XyY(*d50, 1.0)), gamma(1.8)), 2.1),
        ("gray-v4-para", "Gray, sRGB curve, v4", lcms.cmsCreateGrayProfile(C.byref(XyY(*d50, 1.0)), para(*SRGB_CURVE)), 4.3),
    ]
    for name, text, h, version in gray_cases:
        path = save(h, name, text, version)
        reference(path, gray).save(os.path.join(OUT, name + ".png"))

    # Gray with the Lab connection space: the curve gives L*.
    h = lcms.cmsCreateGrayProfile(C.byref(XyY(*d50, 1.0)), table(lambda v: v, 256))
    lcms.cmsSetPCS(h, sig("Lab "))
    path = save(h, "gray-lab-v2", "Gray, L* curve, Lab, v2", 2.1)
    reference(path, gray).save(os.path.join(OUT, "gray-lab-v2.png"))

    path = lut_profile("gray-mab-v4", "Gray lutAtoBType A2B0, v4", "mAB", "Lab ", 4.3, gray=True)
    reference(path, gray).save(os.path.join(OUT, "gray-mab-v4.png"))

    make_images(rgb)
    print("\n".join(sorted(os.listdir(OUT))))
    print("\n".join(sorted(os.listdir(IMAGES))))


def make_images(rgb):
    import subprocess
    import zlib

    os.makedirs(IMAGES, exist_ok=True)

    def icc(name):
        with open(os.path.join(OUT, name + ".icc"), "rb") as f:
            return f.read()

    def expected(image, profile, name):
        src = ImageCms.ImageCmsProfile(io.BytesIO(icc(profile)))
        out = ImageCms.profileToProfile(image, src, ImageCms.createProfile("sRGB"), outputMode="RGBA" if image.mode == "RGBA" else "RGB", flags=ImageCms.Flags.NOOPTIMIZE)
        out.save(os.path.join(IMAGES, name + ".expected.png"))

    p3 = icc("p3-v4-para")
    rgb.save(os.path.join(IMAGES, "p3.png"), icc_profile=p3)
    rgb.save(os.path.join(IMAGES, "p3.tif"), icc_profile=p3, compression="tiff_lzw")
    rgb.save(os.path.join(IMAGES, "p3.webp"), icc_profile=p3, lossless=True)
    expected(rgb, "p3-v4-para", "p3")

    alpha = rgb.copy()
    alpha.putalpha(Image.linear_gradient("L").resize(rgb.size))
    alpha.save(os.path.join(IMAGES, "p3-alpha.png"), icc_profile=p3)
    expected(alpha, "p3-v4-para", "p3-alpha")

    rgb.save(os.path.join(IMAGES, "lut.png"), icc_profile=icc("mab-lab-v4"))
    expected(rgb, "mab-lab-v4", "lut")

    ramp = Image.new("L", (256, 4))
    ramp.putdata([x for _ in range(4) for x in range(256)])
    ramp.save(os.path.join(IMAGES, "gray.png"), icc_profile=icc("gray-v2-gamma"))
    expected(ramp, "gray-v2-gamma", "gray")

    palette = rgb.crop((0, 0, 16, 16)).quantize(colors=200, method=Image.Quantize.MEDIANCUT)
    palette.save(os.path.join(IMAGES, "palette.png"), icc_profile=p3)
    expected(palette.convert("RGB"), "p3-v4-para", "palette")

    # gAMA 1.0 (100000), no sRGB, iCCP or cHRM: linear values, so the sRGB result is the sRGB curve of each sample.
    buffer = io.BytesIO()
    rgb.save(buffer, format="PNG")
    png = buffer.getvalue()
    gama = b"gAMA" + (100000).to_bytes(4, "big")
    chunk = (4).to_bytes(4, "big") + gama + zlib.crc32(gama).to_bytes(4, "big")
    with open(os.path.join(IMAGES, "gamma.png"), "wb") as f:
        f.write(png[:33] + chunk + png[33:])
    lin = np.asarray(rgb, dtype=np.float64) / 255
    enc = np.where(lin <= 0.0031308, lin * 12.92, 1.055 * lin ** (1 / 2.4) - 0.055)
    Image.fromarray(np.clip(np.round(enc * 255), 0, 255).astype(np.uint8), "RGB").save(os.path.join(IMAGES, "gamma.expected.png"))

    # avifenc keeps the PNG's ICC profile unless told not to; the AVIF must describe its colors by CICP alone.
    subprocess.run(["avifenc", "--lossless", "--cicp", "12/13/0", "-y", "444", "--ignore-icc", os.path.join(IMAGES, "p3.png"), os.path.join(IMAGES, "p3.avif")], check=True, capture_output=True)

    # HEIC (x265, 4:2:0) with CICP 12/13/6, from the samples without a profile; checked against the CICP transform
    # (lossless HEIC encoding swaps channels in this libheif).
    subprocess.run(["heif-enc", "-q", "90", "--colour_primaries=12", "--transfer_characteristic=13", "--matrix_coefficients=6", os.path.join(OUT, "samples.png"), "-o", os.path.join(IMAGES, "p3.heic")], check=True, capture_output=True)

    rng = np.random.default_rng(7)
    y, x = np.mgrid[0:768, 0:1024]
    photo = np.stack([(x * 255 / 1023), (y * 255 / 767), ((x + y) % 256)], axis=-1) + rng.normal(0, 6, (768, 1024, 3))
    Image.fromarray(np.clip(photo, 0, 255).astype(np.uint8), "RGB").save(os.path.join(IMAGES, "p3.jpg"), quality=92, icc_profile=p3)
    rgb.save(os.path.join(IMAGES, "p3-small.jpg"), quality=92, icc_profile=p3)


if __name__ == "__main__":
    main()
