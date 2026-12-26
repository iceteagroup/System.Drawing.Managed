# System.Drawing.Engine (rewrite in progress)

The clean-room engine that replaced the third-party imaging, drawing and font libraries SDM used to vendor. Plan:
`docs/rewrite/PLAN.md`; clean-room rules: `docs/rewrite/CLEAN-ROOM.md`.

Everything here is `internal`, namespace `System.Drawing.Engine.*`, and is compiled both into the library (net8.0
to net10.0) and standalone by `tests/System.Drawing.Engine.Tests` (fast builds, without the public API). The public API is wired
to the engine by the coordinator, replacing the vendored code of that area in place (there is no runtime
switch), once a stream's exit criteria are met.

## Streams and folder ownership

Each stream works on its own branch `42/replacement-<stream>` and edits only its folders. Shared contracts (marked in
their doc comments) change only through the coordinator.

| Stream | Folders | Scope (phase) |
|---|---|---|
| H | `tests/System.Drawing.Corpus/`, `docs/rewrite/HARNESS.md` | Golden corpus and harness (0) |
| P | `Engine/Pixels/` | PixelBuffer (owner), all GDI+ pixel formats, conversions, palettes, LockBits helpers, RotateFlip, resampling (1-2) |
| R | `Engine/Raster/` | Scanline coverage rasterizer, compositor, scan-band regions, clip masks, pixel-offset rules (1) |
| S | `Engine/Geometry/` | Flattening, transforms, stroker (joins, caps, dashes, compound, custom caps), Widen, hit testing (1) |
| B | `Engine/Paint/` | Solid, hatch (53), linear and path gradients, texture (WrapModes, interpolation) as `IPaintSource` (1) |
| C1 | `Engine/Codecs/Png/`, `Bmp/`, `Ico/`, `Engine/Codecs/Common/` | PNG (animated too), BMP/DIB, ICO/CUR decode and encode (2) |
| C2 | `Engine/Codecs/Gif/` | GIF decode (animated) and encode with a quantizer (2) |
| C3 | `Engine/Codecs/Jpeg/` | JPEG decode (baseline, progressive, CMYK/YCCK, EXIF) and baseline encode (2) |
| F1 | `Engine/Text/OpenType/` | OpenType/TrueType/CFF/CFF2/TTC/WOFF parsing, outlines through `IPathSink`, metrics, kerning, font discovery (3); TrueType bytecode interpreter and GDI+ grid-fitting policy (`Hinting/`, round 3) |
| U | `Engine/Text/Unicode/` | UAX #9 bidi, #14 line breaking, #29 graphemes, #24 scripts, tables generated from Unicode data (3) |
| C4 | `Engine/Codecs/Tiff/` | TIFF decode (multi-page, LZW/PackBits/Deflate/CCITT/JPEG) and encode (4) |
| C5 | `Engine/Codecs/WebP/` | WebP decode (VP8, VP8L, alpha, animation) and encode (4) |
| C6 | `Engine/Codecs/Jpeg2000/`, `Psd/`, `Raw/` | JPEG 2000 decode (through the PDF engine's decoder, `NET/System/Drawing/Pdf/Engine/Imaging/Codecs/Jpx/`), the flattened picture of PSD and PSB files, the JPEG preview of camera raw files |
| C7 | `Engine/Codecs/Jxl/` | JPEG XL decode (VarDCT, modular, recompressed JPEG, animation), ported from libjxl |
| W3 | `Engine/Text/Layout/` | GDI+ `StringFormat` layout (padding, tracking, wrap, trim, tabs, hotkeys, bidi, vertical), basic Arabic joining, glyph geometry for DrawString/AddString (3) |
| W2 | `NET/System/Drawing/Graphics.FillCore.cs`, `Region.cs`, brushes, pens; `Engine/Raster/SupersampleRasterizer.cs`, `HairlineRasterizer.cs` | Graphics on the engine: fills, strokes, hairlines, GDI+ 8x4 box-filter antialiasing, clips and regions as scans, brushes as paint sources, DrawImage, containers and page units (round 2) |
| SH | `Engine/Text/Shaping/`, `tools/Engine/Shaping/` | GSUB/GPOS lookup engine (all lookup types, GDEF flags), shapers (cursive joining, Hebrew, Indic, USE, default), clusters in `Engine/Text/Layout` (round 3) |

Shared contracts today: `Pixels/PixelLayout.cs`, `Pixels/PixelBuffer.cs`, `Geometry/IPathSink.cs`,
`Geometry/Polygon.cs`, `Paint/IPaintSource.cs`, `Codecs/DecodedImage.cs`.

## Rules

- Clean room: read `docs/rewrite/CLEAN-ROOM.md` first.
- No dependencies outside the BCL. Untrusted input: bounds-check everything, `checked` arithmetic for sizes, limits.
- Tests go in `tests/System.Drawing.Engine.Tests/<Stream>/`. Build and test with
  `dotnet test tests/System.Drawing.Engine.Tests` (seconds); build the whole library before handing back.

Test classes are public (xUnit), so pass engine enums to `[Theory]` methods as `int` and cast inside.
