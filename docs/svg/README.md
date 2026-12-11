# SVG renderer

`System.Drawing.Svg` is a managed, clean-room SVG 1.1 (plus common SVG 2) renderer that draws through the
System.Drawing.Managed API. It is part of the SDM assembly (net48, net8.0, net9.0, net10.0, net11.0).

```csharp
using System.Drawing.Svg;

var doc = SvgDocument.Load("drawing.svg");          // no external resources unless a resolver is given
using Bitmap bitmap = doc.ToBitmap(800, 600, new SvgRenderOptions { Background = Color.White });
```

## SVG as an image

Beyond GDI+ (which cannot load SVG and throws `OutOfMemoryException` from `Image.FromFile`), SDM loads SVG and
gzip-compressed SVG (.svgz) like any other image format, as if it were a .wmf:

```csharp
using Image image = Image.FromFile("logo.svg");      // a System.Drawing.Svg.SvgImage
g.DrawImage(image, new Rectangle(0, 0, 640, 480));   // rendered as vectors: sharp at any size
image.Save("logo.png", ImageFormat.Png);             // a raster of Width x Height
image.Save(stream, ImageFormat.Svg);                 // the original bytes
SvgDocument doc = ((SvgImage)image).Document;        // the renderer API
```

`new SvgImage(path)` and `new SvgImage(stream)` load one directly. The class and `ImageFormat.Svg` exist on every
target.

**Tint.** `SvgImage.TintColor` and `SvgRenderOptions.TintColor` draw every paint in one colour with its own alpha;
the tint is stored in the saved SVG bytes as a processing instruction. See the SVG section of the
[main README](../../README.md#svg).

**Detection** is by content, never by file extension, and only after the metafile and raster signatures have failed
(on net48: after GDI+ has rejected the data), so no other format is affected (`SvgImageSniffer`):

- an optional UTF-8 or UTF-16 (LE/BE, with or without a byte order mark) encoding; other ASCII-compatible encodings
  that the XML declaration names and the XML reader supports (ISO-8859-1, for example) work too;
- then the XML prolog: white space, the XML declaration, comments, processing instructions and one document type
  declaration (internal subset included);
- then the root element, which must be `svg` in the SVG namespace or in no namespace (what the loader renders); a
  prefixed root (`<s:svg>`) must declare its prefix on the root element;
- gzip data (magic `1F 8B`) is decompressed, at most 256 KB, and checked the same way;
- at most 256 K characters are examined. XHTML with an inline `<svg>`, other XML, JSON or text is not SVG.

Data detected as SVG that fails to load (malformed XML, no renderable root, an invalid size, a limit exceeded) is a
corrupt image: `ArgumentException` ("Parameter is not valid.") from `Image.FromStream`, the `Bitmap` and `SvgImage`
constructors, `OutOfMemoryException` from `Image.FromFile` on net8.0 and net9.0 (`ExternalException` on net10.0 and net11.0), exactly as for a corrupt PNG (on net48,
where `Image.FromFile` reads through `FromStream`, `ArgumentException` as for a corrupt PNG there).

**Security**: an image is loaded with the defaults of `SvgLoadOptions`: no resolver (no external file, URL, image,
style sheet or `use` is fetched), DTD entities expanded only internally (no external entities or DTDs, entity
expansion limited) and the `SvgLimits` defaults (32 MB input, also after gzip decompression; elements, depth, `use`
instances, pixels, blur; see [Limits and cancellation](#limits-and-cancellation)). Scripts never run. Use `SvgDocument.Load` with a resolver to render documents with external
resources.

**Semantics**, like a `Metafile`:

| | `SvgImage` | `Metafile` |
|---|---|---|
| `Width`, `Height` | intrinsic size at 96 dpi rounded up (`width`/`height`, else `viewBox`, else 300 x 150), at least 1 | frame in device units |
| `HorizontalResolution`, `VerticalResolution` | 96 | of the reference device |
| `PhysicalDimension` | 0.01 mm | 0.01 mm |
| `PixelFormat` | `Format32bppArgb` | `Format32bppRgb` |
| `Flags` | `Scalable \| HasAlpha \| ReadOnly` | same |
| `RawFormat` | `ImageFormat.Svg` (`d296f5a2-9b16-4aa7-ac9c-20fab3163984`, "Svg") | `Wmf` / `Emf` |
| `DrawImage` (every overload, source rectangles, parallelograms, world transform, clip, page unit) | rendered as vectors by `SvgDocument.Render`: the same pixels as `Render` into the destination rectangle | played as vectors |
| `DrawImage` with `ImageAttributes` | the source part rendered at the destination resolution, then drawn with the attributes (a wrap mode that samples outside the image draws the raster) | the raster |
| `Save` to a raster format, `TextureBrush`, `Palette` | a raster of `Width` x `Height` created on first use (net48: when loaded), released by `Dispose` | same |
| `new Bitmap(image)`, `new Bitmap(image, w, h)`, `GetThumbnailImage` | rendered at that size (`ImageFormat.MemoryBmp`) | played at that size |
| `new Bitmap("x.svg")`, `new Bitmap(stream)` | the document rendered at its size | the metafile played at its size |
| `Save(ImageFormat.Svg)`, `Save()` without format | the original bytes (with a `<?sdm-tint #AARRGGBB?>` instruction when `TintColor` is set) | (raster) |
| `Clone` | a new `SvgImage` with its own document and the same `TintColor` | a new `Metafile` |
| `GetFrameCount`, `PropertyItems` | 1, none | 1, none |
| `Graphics.FromImage`, `RotateFlip` | `OutOfMemoryException`, `NotImplementedException` | same |

Each `SvgImage` owns its document, so separate images on separate threads are independent; the size in whole pixels
is rounded up, and a size within 0.001 pixel of a whole number is that number. The renderer keeps its own pixel
conventions (no box filter, the legacy image pixel convention, its kerning) whatever the settings of the target
`Graphics`. On net48 the image proxies a GDI+ bitmap rendered when it is loaded (so a document larger than 64
megapixels cannot be loaded there), and DrawImage renders through the GDI+ `Graphics` proxy. GDI+ keeps the
transformation of a `BeginContainer` outside the world transformation, so inside a scaled container the offscreen
layers of the renderer (group opacity, masks, filters) are sized for the container's coordinates on net48;
net8.0 to net11.0 fold the container transformation in.

| Where | What |
|---|---|
| `Shared/System/Drawing/Svg/` | Renderer sources (public API in the folder root, internals in sub-namespaces) |
| `tests/System.Drawing.Svg.Tests/` | Unit tests and the W3C SVG 1.1 conformance harness with its committed baseline |
| `tools/SvgRender/` | CLI: render, W3C run, image compare, benchmark |
| `samples/` | Sample SVGs, their generator and the Chrome comparison script |

Documents:

- [PLAN.md](PLAN.md): design, architecture, public API, security model and the SDM gaps found.
- [TESTS.md](TESTS.md): running the unit tests and the W3C suite, the metric, the baseline and the report;
  the SvgRender CLI.
- [CLEAN-ROOM-NOTES.md](CLEAN-ROOM-NOTES.md): provenance, the projects studied and their licences, the
  specifications used, and the licence of the W3C test suite (downloaded at test time, never committed).
- [../../samples/README.md](../../samples/README.md): the sample SVGs and the comparison with Chrome.

## Limits and cancellation

`SvgLimits` (`SvgLoadOptions.Limits`) bounds what a hostile or runaway document can cost. When a limit is reached,
the offending part (the element, instance, layer, resource or image) is skipped, everything already drawn stays, and
the render ends normally with a `LimitExceeded` warning in `SvgRenderResult.Warnings` (one per limit and render): a normal
document is never affected and a hostile one ends in bounded work. (A document loaded as an `Image` that exceeds a limit
of the loader fails to load, see above.)

| Limit | Default | What it bounds |
|---|---|---|
| `MaxInputBytes` | 32 MB | the document, also after gzip decompression |
| `MaxEntityExpansion` | 1,000,000 | characters produced by internal entity expansion |
| `MaxElements`, `MaxDepth` | 200,000, 256 | elements and nesting depth |
| `MaxUseInstances` | 100,000 | element instances created by `<use>` |
| `MaxExternalResources` | 256 | resources fetched per document |
| `MaxPixels` | 64 megapixels | the output, any offscreen layer and any raster `<image>` (its header is checked before it is decoded) |
| `MaxBlurDeviation` | 512 | the blur standard deviation of a filter, in device pixels |
| `MaxTextLength` | 100,000 | characters laid out in one text element |
| `MaxReferenceInstances` | 100,000 | per render: every marker placed, pattern tile rendered, clip path or mask built and nested SVG image drawn counts one, however deeply nested; a pattern tile that is shared by several shapes counts once |
| `MaxRenderedElements` | 2,000,000 | per render: every visit of an element, those of marker, pattern, mask, clip path and `<use>` instances included |
| `MaxLayerPixels` | 4 gigapixels | per render, cumulative: the pixels of all the offscreen layers created (opacity groups, masks, patterns, filters, clip layers) added up, so many large layers cannot multiply the work even when each one is within `MaxPixels` |

`MaxReferenceInstances`, `MaxRenderedElements` and `MaxLayerPixels` count over the whole render, not per element: chained
references (a marker whose content has markers, a pattern filled with another pattern) share one budget. When one is
exceeded, the instance (or element, or layer) that would pass it is skipped, everything already drawn stays, and the
render ends normally with the warning.

`SvgRenderOptions.CancellationToken` abandons a render from the outside. The token is checked at every element boundary
and at every marker, pattern, mask and clip path instance; a cancelled render throws `OperationCanceledException` and
the target keeps what was drawn so far. The limits bound the amount of work and the token bounds the time, so a
service that renders untrusted documents passes a token from a `CancellationTokenSource` with a timeout:

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
using Bitmap bitmap = doc.ToBitmap(800, 600, new SvgRenderOptions { CancellationToken = cts.Token });
```
