# Clean-room rules for the engine rewrite

The new engine must be our own code, written from public specifications and from observed GDI+ behaviour, so that
System.Drawing.Managed no longer depends on the licence of the third-party libraries it used to vendor.

## Never read, copy or paraphrase

- The third-party imaging, drawing and font libraries that SDM 4.2 vendors, including their tests. Do not open, grep
  or diff those files. The only exception is the coordinator checking which public SDM members call into them.
- Other implementations: SkiaSharp/Skia, libgdiplus, Wine, FreeType, HarfBuzz, stb_*, libpng, zlib
  (use `System.IO.Compression`), libjpeg/libjpeg-turbo, giflib, libtiff, libwebp, Pillow, ICU, fontkit, opentype.js,
  pdf.js, LibreOffice, ImageMagick, .NET's own System.Drawing.Common/GDI+ wrappers' internals, or any other renderer,
  codec or font library, whatever its licence.
- Stack Overflow answers or blog posts containing implementation code for these algorithms.

## Allowed sources

- Specifications: PNG (W3C 3rd ed.), RFC 1950/1951, ITU-T T.81, JFIF, EXIF/CIPA DC-008, ICC, GIF89a, BMP/DIB/ICO
  (Microsoft docs), TIFF 6.0 and technical notes, RFC 9649 and RFC 6386 (WebP), OpenType 1.9 / ISO 14496-22, Apple
  TrueType Reference Manual, Adobe TN #5176/#5177, CFF2, WOFF 1/2 (+ RFC 7932), Unicode UAX #9/#14/#24/#29 and the
  Unicode Character Database (Unicode License v3: tables may be generated from the data files), [MS-WMF],
  [MS-EMF], [MS-EMFPLUS].
- Microsoft's public System.Drawing / GDI+ API documentation (behaviour, not source).
- Textbook algorithms you can write from your own knowledge (scanline polygon filling, Bézier subdivision, Wang's
  formula, de Casteljau, IDCT factorizations from the literature, LZW, Huffman decoding, octree quantization, ...).
- This repository's own non-vendored code (`NET/`, `Shared/`, `Polyfills/`) and the probes/tests we wrote.
- Observed behaviour: golden images and numbers recorded from GDI+ by the harness.
- Ice Tea Group's own code from other products, relicensed MIT by the owner: the Wisej.AI.Pdf reader and renderer
  (Luca, 2026-12-07; `docs/pdf/PLAN.md`). It is imported with its notices: the PDF encoding and CFF tables it
  generated from pdf.js data files stay with their Apache-2.0 notice, the SWOP CMYK polynomial is replaced. The
  "never read" list still applies to everything else, pdf.js included.
- libjxl, for the JPEG XL decoder only (`NET/System/Drawing/Engine/Codecs/Jxl`; Luca, 2026-12-26). The ported files say
  so, and its BSD notice is in `THIRD-PARTY-NOTICES.txt`.

## Notes

Record in your hand-back which specification sections you used. When unsure whether a source is allowed, do not
read it and ask the coordinator.
