# PDF as an image format: plan

Branch `42/pdf`, cut from `4.2.0`. Assessment: the "PDF as an image format in System.Drawing.Managed" document of
the project thread (2026-12-07).

## Goal

PDF behaves like any other image format in SDM, without a public PDF object model:

- `Image.FromFile("a.pdf")` / `Image.FromStream` return an image that stays vector. Pages are frames
  (`FrameDimension.Page`, `SelectActiveFrame`). `Graphics.DrawImage` plays the page as vectors at any scale, rotation
  or skew, like `SvgImage` and `Metafile`. Pixel access rasterizes the active page.
- `image.Save(..., ImageFormat.Pdf)` writes any image as PDF: bitmaps as raster pages, `Metafile` (WMF, EMF, EMF+),
  `SvgImage` and PDF pages as vector pages, with text written as text (embedded font subsets and ToUnicode).
- Multipage: multi-frame TIFF images write one page per frame; `Save(MultiFrame)` + `SaveAdd` + `Flush` write one page
  per added image, each raster or vector.

## Decisions

- **Sources.** The PDF reading and rendering engine is Wisej.AI.Pdf (Ice Tea Group's own code), moved into SDM and
  relicensed MIT (Luca, 2026-12-07). The object and file writer follows Wisej.NET-Documents' C# writer (same origin).
  The vector PDF drawing target and font subsetting are new SDM code. No JavaScript is involved.
- **No new dependencies (Luca, 2026-12-07).** The PDF support adds no NuGet package, native library or Wisej
  assembly to SDM, in any phase: Wisej.AI.Pdf's code is copied into SDM's source (MIT), not referenced, and only
  .NET's own `System.IO.Compression` is used for Flate.
- **No public object model.** Everything PDF-specific is `internal` (namespace `System.Drawing.Pdf.*`). The public
  additions are `ImageFormat.Pdf`, a PDF `ImageCodecInfo` and, in phase 3, the `PdfImage` image class.
- **Clean-room rule (decided, Luca 2026-12-07).** `docs/rewrite/CLEAN-ROOM.md` now allows Ice Tea Group's own
  Wisej.AI.Pdf code, imported with its notices. Wisej.AI.Pdf does not use pdf.js or libjpeg and contains no code from
  them. Its notices list three data items taken from pdf.js data files and one precautionary note:
  - the simple-font encoding tables (`Fonts/Encodings.Data.cs`) and the CFF standard strings, charsets, encodings
    and Macintosh glyph order (`Fonts/Programs/FontTables.cs`): specification data (PDF Annex D, Adobe TN #5176)
    whose source file was pdf.js's copy; kept as they are, with the Apache-2.0 notice in `THIRD-PARTY-NOTICES.txt`;
  - the SWOP CMYK polynomial (`Graphics/ColorSpace.cs`): coefficients published by pdf.js, in no specification;
    replaced by a plain DeviceCMYK conversion (and the ICC engine where the file has a profile);
  - the arithmetic-coding JPEG decoder: its notice says it follows the structure of libjpeg's `jdarith.c`, while the
    code itself is written from ITU-T T.81 Annex D; imported with that attribution (SDM's own JPEG decoder handles
    the other DCTDecode images).
- **Licence data files.** The Adobe CMap and glyph-list data (BSD-3-Clause and Adobe's terms) keep their notices in
  `THIRD-PARTY-NOTICES.txt`.

## Phases

| Phase | Deliverable | Estimate |
|---|---|---|
| 1. Raster save | `ImageFormat.Pdf`, codec entry, internal PDF object writer; bitmaps to PDF (Flate, SMask alpha, gray, bilevel, indexed, JPEG passthrough for undecoded JPEG files, CMYK JPEG); multipage TIFF; `Save(MultiFrame)`/`SaveAdd`; metafiles and SVG rasterized for now | 1 to 1.5 weeks |
| 2. Vector save | Internal recorder seam extracted from `MetafileRecorder`; `PdfPageRecorder` (paths, pens, brushes, gradients as shadings, hatch and texture as patterns, clips, alpha, images, text with TrueType subsets and ToUnicode, raster islands for ROPs, SourceCopy and image attributes); metafiles, SVG and PDF pages saved as vectors; vector `PdfPrintController` | 4 to 6 weeks |
| 3. Load and rasterize | Wisej.AI.Pdf engine (IO, objects, filters, security, fonts, colour spaces, functions, shadings, JPX, JBIG2, CCITT) under `NET/System/Drawing/Pdf`, without its extraction code; `PdfImage : Image` with pages as frames; rasterized by the engine's own renderer | 2 to 3 weeks |
| 4. Vector playback | Device interface in the renderer; `Graphics` device; `Graphics.DrawImage` of a `PdfImage` as vectors (glyphs as outlines); soft masks and non-separable blend modes as raster islands | 3 to 4 weeks |
| 5. Hardening | Corpus (our own files), round trips (WMF to PDF to PNG), fuzzing, net48 checks, docs | 2 weeks |

Phases 1 and 3 are independent. Phase 2 is where WMF text becomes vector PDF text.

## Phase 1 design

- `ImageFormat.Pdf`: GUID `{a5c1d5f0-7c4b-4e2e-9b8f-5d0f2c3e4a71}`, `ToString()` "Pdf".
- `ImageCodecInfo`: "PDF", `*.PDF`, `application/pdf`, signature `%PDF-`; encoder only in phase 1 (decoder from
  phase 3); `SupportBitmap | SupportVector | Builtin`. Returned by `GetImageEncoders` (after the GDI+ encoders, so
  their order is unchanged).
- `Image.Save` with the PDF encoder goes to `PdfImageEncoder`, which works on images, not only pixels, so later
  phases can write metafiles, SVG and PDF pages as vectors and an undecoded JPEG file as it is.
- Page size: pixels at the image resolution (`HorizontalResolution`, `VerticalResolution`; 96 dpi when the image has
  none), in points. A metafile or SVG keeps its physical size.
- Raster pages, by pixel format:
  - an undecoded JPEG file (gray, RGB or CMYK): the file bytes as they are (DCTDecode), Adobe-inverted CMYK with a
    `/Decode` array;
  - 1 bpp with a black and white palette: 1-bit DeviceGray; other indexed formats: an `/Indexed` colour space over
    DeviceRGB, with an SMask when palette entries are translucent;
  - 16 bpp grayscale: 8-bit DeviceGray; images whose pixels are all gray: DeviceGray;
  - others: 8-bit DeviceRGB, with an SMask from the alpha channel when it is not fully opaque;
  - streams compressed with FlateDecode; `Encoder.Compression` with `EncoderValue.CompressionNone` writes them
    uncompressed (debugging); `Encoder.Quality` re-encodes non-JPEG pages as JPEG (lossy) when given.
- Multipage: a TIFF image saved as PDF writes all its pages. `Save(stream, pdfCodec, SaveFlag = MultiFrame)` starts a
  file and `SaveAdd(image, ...)` adds pages; each page is kept as an image clone (not only pixels) so vector pages
  work in phase 2.
- The printing `PdfWriter` (raster pages of `PdfPrintController` and the CUPS backend) moves onto the same object
  writer in phase 2, when print pages become vector.

## Phase 2 status (2026-12-07)

Done:
- `GraphicsRecorder`, the internal recording seam shared by `MetafileRecorder` and `PdfPageRecorder`. The PDF recorder
  reads the state of the graphics at each drawing call (world-to-device transformation, effective clip); device space
  is the page at 96 dpi.
- Paths and fill modes, solid colours with ExtGState alpha, clip paths from the region tree (scans otherwise), native
  pens when their caps, joins and dashes exist in PDF (widened and filled otherwise), bitmaps as image XObjects
  (undecoded JPEG kept), other brushes as raster islands at twice the device resolution clipped by the vector outline.
- `Metafile` and `SvgImage` pages are played into the recorder.
- Text as PDF text (9.4, 9.7, 9.10): TrueType faces embedded as subsets (glyph ids kept, unused glyphs emptied; `head`,
  `hhea`, `hmtx`, `maxp`, `loca`, `glyf`, `cvt `, `fpgm`, `prep`, `name`, `OS/2`, `post` v3), Type 0 fonts with
  `Identity-H` and an identity `CIDToGIDMap`, `ToUnicode` from the layout's clusters, one `TJ` per run with the
  layout's positions, decorations as paths. A face is written once per document.

Known gaps (outlines or raster islands meanwhile):
- Text in variable faces and CID-keyed CFF faces, colour glyphs, and text with non-solid brushes is drawn as glyph
  outlines (not selectable). Since 2026-12-07 CFF faces that are not CID-keyed are embedded whole (FontFile3
  OpenType, CIDFontType0, up to 8 MB of CFF), and simulated italic (sheared text matrix) and bold (fill and stroke,
  render mode 2) are text.
- Path gradients as shadings (linear gradients are axial shadings since 2026-12-07, when the path stays inside the
  gradient band, without gamma correction and with one alpha). Since 2026-12-07 hatches are coloured tiling patterns
  whose 8x8 cell is drawn as vector rectangles in device space at the rendering origin (identical to the raster
  output at 96 dpi), and tiled textures without image attributes are tiling patterns of their texels under the brush
  and world transforms; flipped and clamped textures stay raster islands, and viewers may sample texels without
  the bilinear filtering of the raster backend.
- Vector `PdfPrintController`: done 2026-12-07 as an opt-in `VectorPages` property (each page is recorded into a
  metafile at 96 dpi and played into the PDF page recorder; the default stays raster).

## Phase 3 status (2026-12-07)

Done:
- The Wisej.AI.Pdf reader and renderer are in `NET/System/Drawing/Pdf/Engine` (namespace `System.Drawing.Pdf.Engine`,
  every type internal), copied from Wisej.AI.Pdf `0c04359` with the MIT header. Not imported: the extraction, layout,
  output and model namespaces (text and table extraction). Changes: the clashing types renamed (`Bitmap` to
  `PaintBitmap`, `SystemFonts` to `SubstituteFonts`), the extraction methods of `PdfDocument` removed, a minimal
  `PdfImageOptions`, fractional dpi in `PageRenderer`, the SWOP polynomial replaced by the DeviceCMYK formulas of the
  specification (10.4.2.4). Its notices are in `THIRD-PARTY-NOTICES.txt`; the style analyzers are off for that folder.
- `PdfImage : Image` (public, `System.Drawing.Pdf`): `Image.FromFile`/`FromStream` return one for data with `%PDF-` in
  the first kilobyte; pages are frames of `FrameDimension.Page` (`SelectActiveFrame`), the size is the active page at
  96 dpi; the raster (white background) is rendered on first use; saving as PDF writes the original bytes;
  `new Bitmap(pdfStream)` renders the first page.
- DrawImage renders the visible part of the source rectangle at the destination resolution (sharp at any zoom).

Known gaps:
- DrawImage into a metafile or PDF recording embeds the 96 dpi raster (phase 4 plays the page as vectors).
- Non-embedded fonts are substituted by the engine's own search of the system font folders, not SDM's font
  collection.
- Encrypted documents that need a password do not open.

## Phase 4 status (2026-12-07)

Done:
- Vector playback in the engine: `Renderer.VectorTarget` (`IVectorTarget`) receives the fills, strokes and clips in
  device space instead of the rasterizer; clipping paths are kept in the state (`VectorClip`); `PageRenderer.Play`.
- `PdfVectorPlayer` draws them on a `Graphics`: solid fills as brushes, strokes as pens in user space under the CTM
  (caps, joins, miter limit, dashes, zero width as the thinnest line), images as images, shadings and tiling patterns
  as raster islands at two to eight times the destination resolution clipped by the vector outline.
- Saving an unchanged `PdfImage` as PDF (`Save(path)`, `Save(stream, ImageFormat.Pdf)`) writes the original bytes.
- `DrawImage` of a `PdfImage` into a PDF page recording (the PDF encoder with parameters, `SaveAdd`) copies the page as
  a form XObject (2026-12-07, `PdfPageImporter`): the content stream, the normal appearances of the displayed
  annotations, and every object they use (fonts, images, shadings, patterns, graphics states with blend modes and soft
  masks, optional content groups) copied as they are, once per file. Text stays text with its embedded fonts,
  transparency stays as it was, hidden layers stay hidden (`/OCProperties` of the written file), and the page keeps its
  exact size and rotation. Not copied: the page tree (references to pages become null), links, forms (AcroForm fields
  are kept as their appearances), structure and metadata.
- `DrawImage` of a `PdfImage` into a metafile plays the page as vectors (text as glyph outlines).

Known gaps of metafile playback (a PDF target copies the page instead):
- Blend modes are not applied (they need the backdrop). Soft masks are raster islands: a transparency group under a
  soft mask becomes one island with the group alpha and the mask applied, other painting under a soft mask an island per
  operation (up to 16 M pixels each, otherwise painted unmasked), clipped by the vector clip.
- Text is played as glyph outlines.
- Images are written at full size; a JPEG image (DCTDecode, 8-bit gray or RGB, no masks, decode array or DCT
  parameters) stays an undecoded JPEG bitmap.
