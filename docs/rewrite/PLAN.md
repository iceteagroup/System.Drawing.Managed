# System.Drawing.Managed engine rewrite: plan

Status: **plan only, not approved, nothing executed.**
Update: done. Every target framework runs on the engine.
Scope: replace the vendored third-party imaging, drawing and font libraries in System.Drawing.Managed (SDM)
with our own clean-room engine, keeping SDM's public API, and reach near-complete System.Drawing coverage.

## 1. Why

- **GDI+ parity.** The vendored imaging library's model differs from GDI+ in ways we keep patching:
  - polygon-clipper regions versus GDI+ scan regions;
  - a clip processor that clones the whole image for every clipped call;
  - shared mutable drawing options;
  - pixel offset rules;
  - stroker differences.
  In this session alone, 13 SDM issues needed fixes, many in vendored code.
- **Footprint, speed, AOT.**
  - About 260k vendored lines, most unused: image processors, quantizers, the generic pixel pipeline.
  - A purpose-built engine is estimated at 60–90k lines.
  - It can avoid reflection and generic-heavy code paths. That helps native AOT and trimming; see the existing `4.1-aot` branch.

## 2. Today (measured on local `4.2`)

| Part | Lines | Used for |
|---|---|---|
| Vendored imaging library | 194k | Pixel buffers, codecs, resampling, a few processors |
| Vendored drawing library | 17k | Rasterizer, stroker, clipping |
| Vendored font library | 51k | Font parsing, layout, shaping, system fonts |
| SDM `NET/` + `Shared/` | 27k | Public API (87 types, about 1,200 members), plus our own sampled brushes, hairlines, region normalisation |

Codec sizes inside the vendored imaging library:

| Codec | Lines |
|---|---|
| JPEG | 14.3k |
| PNG | 7.5k |
| GIF | 3.8k |
| TIFF | 14.9k |
| WebP | 29.0k |
| BMP | 3.5k |

**Missing from SDM's API today:**
- `Icon`, `IconConverter`;
- `Imaging.Metafile` (WMF/EMF/EMF+; see the separate WMF analysis);
- `ImageAnimator`, `BufferedGraphics` / `BufferedGraphicsContext`;
- `Drawing2D.CustomLineCap`, `AdjustableArrowCap`;
- `Imaging.Encoder` / `EncoderParameters` (quality, compression);
- `System.Drawing.Printing`.

**Out of scope in a managed engine:** APIs bound to Windows handles:
- `Graphics.FromHdc`/`FromHwnd`/`GetHdc`;
- `CopyFromScreen`;
- `Bitmap.GetHbitmap`/`FromHicon`;
- `Font.ToLogFont`/`FromHfont`;
- device printing.

These stay throwing `PlatformNotSupportedException`, or are emulated where cheap; document each one. "Close to 100%" means everything else.

**net48** (branch 42/netfx-managed): the GDI+ proxy `NETFX/` is replaced by the same engine, `NET/` compiled for .NET
Framework with `Polyfills/` and `NET/System/Drawing/Compat`, scalar kernels only.

## 3. Principles

1. **Same public API, same assembly.** Applications see no API change (exception, decided later: `SystemIcons` returns `Icon` objects like System.Drawing.Common, see the README). The engine sits behind internal interfaces, and the public classes keep their current shape.
2. **Clean room, from specifications only.**
   - Never read or copy the vendored libraries, libgdiplus, Skia, FreeType, HarfBuzz, stb, libpng, libjpeg, libtiff, libwebp or similar code.
   - Specifications (all freely available):
     - **Raster formats:**
       - PNG: W3C PNG 3rd Edition; zlib/deflate per RFC 1950/1951, through `System.IO.Compression`;
       - JPEG: ITU-T T.81, JFIF 1.02, EXIF / CIPA DC-008, ICC profile embedding;
       - GIF89a;
       - BMP/DIB: Microsoft documentation;
       - ICO/CUR: Microsoft documentation;
       - TIFF: TIFF 6.0 plus Technical Notes, CCITT T.4/T.6, Adobe Deflate and JPEG-in-TIFF notes;
       - WebP: RFC 9649 (container, VP8L) and RFC 6386 (VP8).
     - **Fonts:** Microsoft/ISO OpenType 1.9 (ISO/IEC 14496-22), Apple TrueType Reference Manual, Adobe TN #5176 (CFF) and #5177 (Type 2 charstrings), CFF2; W3C WOFF 1.0/2.0 with Brotli per RFC 7932, through `System.IO.Compression.BrotliDecoder`.
     - **Unicode:** UAX #9 (bidi), #14 (line breaking), #29 (grapheme/word segmentation), #24 (scripts). The Unicode data files are under the Unicode License v3, which is permissive: generate tables from them at build time.
     - **Metafiles:** [MS-WMF], [MS-EMF], [MS-EMFPLUS] (Open Specifications Promise).
     - **GDI+ behaviour:** Microsoft's GDI+ and System.Drawing documentation, **plus golden images** (§5).
3. **Measured, not assumed, parity.** Every behaviour is verified against real GDI+ output (§5).
4. **Untrusted-input safety.** Codecs and font parsers are fuzzed, bounded (dimension, memory and time limits) and never trust offsets.
5. **Replace one layer at a time, in place.** Each phase ships on its own. There is no runtime switch between implementations: the library always contains exactly one, and an area's vendored code is removed when its replacement lands. Regressions are caught by comparing recorded corpus results of the previous build with the new build.

## 4. Target architecture (`NET/`)

```mermaid
flowchart TB
    api["<b>Public API</b> (unchanged)<br/>Graphics, Bitmap, Image,<br/>Pen, Brushes,<br/>GraphicsPath, Region,<br/>Font, StringFormat, …"]
    subgraph engine ["Engine (internal, new namespace e.g. System.Drawing.Engine)"]
        direction LR
        pixels["<b>Pixels</b><br/>PixelBuffer (all GDI+<br/>PixelFormats incl.<br/>indexed 1/4/8bpp, 16bpp<br/>555/565/1555/gray,<br/>24/32/PArgb/48/64),<br/>conversions, palette,<br/>LockBits (zero-copy<br/>where layout matches)"]
        raster["<b>Raster</b><br/>scanline coverage<br/>rasterizer<br/>(nonzero/even-odd, AA<br/>and aliased, GDI+<br/>pixel-offset rules),<br/>span compositor<br/>(SourceOver/SourceCopy,<br/>premultiplied math,<br/>CompositingQuality/gamma)"]
        geometry["<b>Geometry</b><br/>path flattening,<br/>transforms, stroker<br/>(joins/caps/dash/compound/custom<br/>caps/pen transform),<br/>Widen, hit testing"]
        region["<b>Region</b><br/>scan-based regions<br/>(sorted rectangle bands,<br/>like GDI+); exact set<br/>ops; clip in device<br/>space"]
        paint["<b>Paint</b><br/>solid, hatch (53<br/>patterns), linear/path<br/>gradient, texture (all<br/>WrapModes), sampled<br/>brushes"]
        imaging["<b>Imaging</b><br/>resampling (nearest,<br/>bilinear, bicubic,<br/>high-quality),<br/>ImageAttributes<br/>pipeline, DrawImage<br/>mapping"]
        codecs["<b>Codecs</b><br/>BMP, PNG, GIF<br/>(animated), JPEG,<br/>ICO/CUR, TIFF<br/>(multi-page), WebP;<br/>encoders with<br/>EncoderParameters"]
        text["<b>Text</b><br/>font discovery<br/>(Windows/fontconfig<br/>dirs/macOS),<br/>OpenType/TrueType/CFF<br/>parser, glyph outlines,<br/>metrics, kerning,<br/>GSUB/GPOS (basic<br/>features first), bidi,<br/>line breaking,<br/>StringFormat layout<br/>(wrap, trim, ellipsis,<br/>tabs, hotkey prefix,<br/>vertical, RTL), glyph<br/>cache"]
        metafile["<b>Metafile</b><br/>WMF/EMF/EMF+ parser and<br/>player onto Graphics<br/>(separate analysis)"]
        pixels ~~~ raster ~~~ geometry
        region ~~~ paint ~~~ imaging
        codecs ~~~ text ~~~ metafile
    end
    api --> engine
```

Design notes:
- **The pixel buffer is the single source of truth.** No hidden copies; `Graphics` writes straight into the Bitmap's buffer, so LockBits and Graphics can never diverge (the root cause class of the LockBits corruption bug).
- **Per-call immutable draw state**, so nothing leaks between threads (the root cause class of the shared-options bug fixed in #21).
- **Coverage-mask pipeline:** geometry → coverage spans → paint sampler → compositor. Clip is a span mask intersected per scanline: no full-image clones.
- **Text renders as outlines** through the same rasterizer, with an optional grid-fitting heuristic for small sizes. Pixel-identical GDI+ hinted text is a non-goal; metrics parity (MeasureString, line breaks, alignment) is a goal.

## 5. Verification: the GDI+ golden harness (build this first)

- **Corpus:** C# "drawing scripts", about 2,000 cases grouped per API area. Each is a small function `(Graphics g) => …` or an image-codec round trip.
- **Windows CI job:** runs the corpus against **System.Drawing.Common on Windows (real GDI+)**. It stores PNG goldens plus the numeric results (MeasureString, GetBounds, IsVisible, PathPoints, LockBits bytes, exceptions thrown). Goldens are regenerated only on demand and are versioned.
- **Linux CI job:** runs the same corpus on SDM and compares the images with the full-resolution metric from the SVG harness (antialiasing-tolerant, per-area thresholds). Numeric results are compared exactly or with tolerances. A baseline file plus an HTML report, the same pattern as `tests/System.Drawing.Svg.Tests/Conformance`.
- **Side-by-side mode:** compare two recorded result sets, e.g. the baseline recorded from today's 4.2 build against a build with a replaced area, so every phase proves it is not worse than today. No runtime engine switch.
- **Codec conformance:**
  - PngSuite (permissive licence; check it), plus JPEG, GIF, TIFF and WebP conformance files under permissive licences.
  - Round trips through the new encoders, decoded by .NET on Windows (GDI+/WIC) and by an independent decoder (Python/PIL) in CI.
- **Fuzzing:** SharpFuzz/libFuzzer-style harnesses for every decoder and the font parser, run nightly; a corpus of crashers kept as regression tests.
- **Performance:** BenchmarkDotNet suite (fills, strokes, text, DrawImage, decode/encode) against both the current engine and GDI+ (Windows).

## 5a. Performance targets (a primary goal)

The previous (vendored) engine renders our SVG samples 7-16x slower than Chrome's software rasterizer (Skia) on the
same machine (`samples/compare.js`, in-process medians: 175-639 ms vs 11-87 ms at 800x600). Micro-probes put the
cost in fill throughput (one 800x600 solid rectangle: 20 ms) and in the SVG renderer's own float layers and
per-pixel paint servers (full-canvas gradient 61 ms, group opacity 55 ms).

- **End-to-end goal:** the SVG samples render within **2x of Chrome** after phase 1 is wired in, and within
  **1.5x** after the SVG renderer's layer and paint paths move onto the engine's spans (no full-canvas float
  buffers when only a small area changes; 8-bit premultiplied blending unless a filter needs more precision).
- **Per-component targets** (single thread, Release) are exit criteria of each stream. Examples: an 800x600 solid
  fill < 0.5 ms, an 800x600 linear gradient about 0.2 ms (met), stroke of 10,000 segments < 5 ms, 1080p JPEG
  decode < 15 ms, 1080p PNG decode < 20 ms.
- **Measured continuously:** `SvgRender bench` plus `samples/compare.js` (against Chrome) and a BenchmarkDotNet
  suite per area run in CI. A phase may not land if it makes any benchmark slower than the current engine.
- **No per-call allocations** on the drawing path (per-thread contexts, pooled buffers); allocations per call are
  reported by every benchmark.

## 6. Phases

Each phase has an exit criterion. Estimates assume this session's way of working (parallel AI workstreams, coordinator integration, human review) and do **not** include human review time.

### Phase 0: Foundations (1 week)
- Licence review outcome (decides the priority).
- Golden harness: corpus skeleton, Windows golden job, Linux compare job, report. Port the probes written in this session (LockBits, pen, path, clip, brush, image, font) into the corpus.
- Engine contracts inside SDM (`NET/System/Drawing/Engine`), and the current-build baseline recorded with the corpus.
- **Exit:** the corpus runs on both engines and on Windows GDI+; the baseline is recorded.

### Phase 1: Raster core (2 weeks): replaces the vendored drawing library
- PixelBuffer for 32bpp ARGB/PArgb and 24bpp; the scanline rasterizer; the compositor; scan-based Region; device-space clip.
- Stroker: joins, caps (including anchor and custom caps), dashes, compound arrays, pen transform; Widen; hit testing.
- Brushes on the new sampler. Graphics state (containers, Save/Restore, transforms, page units).
- **Exit:** every Graphics fill/draw/clip corpus case is at least as good as the current engine; the vendored drawing library is removed.

### Phase 2: Pixels and core codecs (2–3 weeks): replaces most of the vendored imaging library
- All GDI+ PixelFormats including indexed and 16bpp; palettes; LockBits zero-copy; Get/SetPixel; RotateFlip; MakeTransparent; resampling; ImageAttributes.
- Codecs, decode and encode:
  - BMP, PNG (including Adam7 and 16-bit);
  - GIF (animated; encoder with octree or median-cut quantizer);
  - JPEG (baseline and progressive decode, arithmetic coding optional, CMYK/YCCK, EXIF orientation and metadata; baseline encoder with quality);
  - ICO/CUR.
- `EncoderParameters`, `PropertyItem`s, `ImageCodecInfo`.
- **Exit:** the codec conformance suites pass, fuzzing runs clean for 24 h, and the vendored imaging library is used only by TIFF/WebP (or not at all).

### Phase 3: Fonts and text (3–4 weeks): replaces the vendored font library
- **Fonts:** font discovery on all three OSes, plus the embedded fallbacks; TrueType/CFF/CFF2 outlines; TTC; WOFF/WOFF2 for PrivateFontCollection; metrics; kerning (kern and GPOS pair); GSUB ligatures; synthetic bold and italic (GDI+ behaviour).
- **Layout:** the full GDI+ `StringFormat` semantics (wrap, trimming, ellipsis variants, tab stops, hotkey prefix, NoClip, LineLimit, vertical, RTL), bidi (UAX #9), line breaking (UAX #14), graphemes (UAX #29).
- **Shaping:** complex-script shaping (Arabic joining, Indic reordering) as a sub-phase; basic coverage first.
- **Exit:** MeasureString and MeasureCharacterRanges parity within tolerance on the corpus; text images within tolerance; the vendored font library is removed.

### Phase 4: Remaining formats and API (3–4 weeks)
- TIFF (multi-page, LZW, PackBits, Deflate, CCITT G3/G4, JPEG-in-TIFF; encoder for LZW/none/CCITT).
- WebP (VP8L lossless decode and encode, VP8 lossy decode; lossy encoder last or optional).
- `Icon` (ICO multi-resolution, `ToBitmap`, `ExtractAssociatedIcon` best effort), `ImageAnimator`, `BufferedGraphics`, `CustomLineCap`/`AdjustableArrowCap`.
- `Metafile`: WMF, EMF and EMF+ playback, per the separate analysis.
- `System.Drawing.Printing`: object model only (PrintDocument, PageSettings, PrinterSettings), with a pluggable "print to image/PDF" back end; no device printing.
- **Exit:** the API surface matches System.Drawing.Common except the documented Windows-bound members; vendored code is fully removed.

**Total:** about 11–14 weeks of agent-driven work, plus review. Phases 1–3 cover the vast majority of real server-side usage.

## 7. Parallel workstreams (for when it is approved)

| Stream | Phase | Depends on |
|---|---|---|
| H: golden harness and CI | 0 | – |
| R: rasterizer, compositor, Region | 1 | engine interfaces |
| S: stroker, Widen, caps | 1 | R's span interface |
| B: brushes and Graphics state | 1 | R |
| P: PixelBuffer, formats, LockBits, resampling | 2 | – |
| C1–C3: codecs (PNG/BMP/ICO; GIF; JPEG) | 2 | P |
| F1: font parsing and outlines | 3 | – |
| F2: layout, bidi, line breaking, StringFormat | 3 | F1 metrics API |
| F3: shaping | 3 | F1 |
| C4–C5: TIFF, WebP | 4 | P |
| M: metafiles | 4 | phase 1 |
| A: missing API types | 4 | phases 1–2 |

Rules as in the SVG project:
- the clean-room brief;
- each stream works in its own worktree and builds against prebuilt references;
- the coordinator integrates and runs the full corpus;
- SDM bug fixes are committed locally on `4.2`.

## 8. Risks

| Risk | Mitigation |
|---|---|
| Text parity: GDI+ hinting and line breaking are hard to match exactly | Target metrics parity; accept glyph-pixel differences; corpus thresholds per area |
| Codec security (malicious files) | Fuzzing, hard limits, no unchecked offsets, `checked` arithmetic in parsers |
| Complex-script shaping scope creep | Ship basic Latin/Cyrillic/Greek/CJK and simple RTL first; shaping as its own sub-phase |
| Performance regressions | Benchmarks per phase against the current engine; SIMD (`Vector<T>`) in span loops |
| No Windows in this environment | Golden generation runs in Windows CI (GitHub Actions `windows-latest`), not locally |
| Behaviour differences customers rely on (today's SDM quirks) | The corpus records today's behaviour; every intended difference goes into the changelog |
| Licence review outcome changes the priority | Phase 0 settles it before any engine work |

## 9. Decisions (made)

1. Licence review: the user started the rewrite (round 1 running since 2026-11-14).
2. Windows goldens: GitHub Actions in a separate CI repository (self-contained corpus copy, System.Drawing.Common on windows-latest).
3. Phase 4 scope (coordinator's judgment, delegated by the user): WebP decode (lossless, lossy, animated) and encode
   (lossless, then lossy) so today's SDM WebP support does not regress; printing = object model plus a print-to-image
   back end, no device printing.
4. No old/new engine switch: areas are replaced in place (principle 5).
5. Target frameworks: net8.0 and net9.0 (`NET/`; net10.0 and net11.0 were added later); net48 keeps proxying real GDI+.
