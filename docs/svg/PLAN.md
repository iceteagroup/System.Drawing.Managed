# Managed SVG renderer: plan

> **Moved into SDM.** The renderer was developed in a standalone repository and now lives in
> System.Drawing.Managed (`Shared/System/Drawing/Svg`, compiled for net48, net8.0, net9.0, net10.0 and net11.0).
> This is the original plan, kept for reference; the layout below shows the paths in SDM.

Status: **draft, waiting for go.**

Decisions so far:
- SDM gaps are fixed in SDM itself: one fix branch and PR each, merged into `4.2`.
- The SVG repo uses a **project reference** to a sibling `System.Drawing.Managed` checkout on `4.2`.
- Target frameworks: **net48 and net8.0**.

## Goal

A fully managed, clean-room SVG renderer that draws through the System.Drawing.Managed
(SDM) public API (`Graphics`, `GraphicsPath`, `Matrix`, `Bitmap`, …). It is developed and
tested in this repository and later moved into SDM.

- Target: SVG 1.1 Second Edition static rendering, plus common SVG 2 behaviours
  (`href`, `paint-order`, `fr`, `transform-origin`). No scripting, animation or DOM events.
- Safe by default: no DTD/external entity resolution, no external fetches (see *External
  resources*), no script execution (see *Scripting*), and limits against hostile input.
- Thread-safe rendering: the document is immutable after load, and every render uses its own state.

## Namespaces and layout

SDM's root namespace is `System.Drawing`, so the renderer lives in **`System.Drawing.Svg`**
(internals in `System.Drawing.Svg.*` sub-namespaces). Files mirror SDM's layout so they
can be moved as-is:

```
Shared/System/Drawing/Svg/         renderer sources, part of the SDM assembly (net48;net8.0;net9.0)
    Dom/  Css/  Styling/  Geometry/  Paint/  Text/  Filters/  Rendering/
tests/System.Drawing.Svg.Tests/    xUnit: unit tests + W3C suite runner + HTML report
tools/SvgRender/                   CLI: svg → png (manual checks, report generation)
samples/                           sample SVGs and the Chrome comparison script
docs/svg/                          this plan, test notes, clean-room notes
```

(In the standalone repository the sources sat under `src/System.Drawing.Svg/Shared/System/Drawing/Svg/`
in a temporary net48;net8.0 project with the same namespaces, so they moved unchanged.)

SDM conventions: `// Copyright (c) Ice Tea Group LLC.` header, tabs, Allman braces,
`this.` qualification, file-scoped namespaces, XML docs on public members, StyleCop clean.

## Public API (draft)

```csharp
var doc = SvgDocument.Load(stream | path | string, SvgLoadOptions? options);
SizeF size = doc.Size;                      // intrinsic size (width/height/viewBox)
doc.Render(Graphics g, RectangleF viewport, SvgRenderOptions? options);
Bitmap bmp = doc.ToBitmap(int width, int height, Color? background = null);
```

Load options cover the base URI, the resource resolver, limits, a user CSS sheet, and a
culture for `systemLanguage`. Render options cover the DPI, the default font family and the
background. `SvgDocument.LoadAsync` resolves external resources asynchronously.
`SvgDocument.Warnings` lists everything that was skipped, and why.

## Architecture (pipeline)

1. **XML → DOM** (`Dom/`). `XmlReader` with `DtdProcessing.Parse`, `XmlResolver = null` (internal entities only) and size limits. External references are fetched through the resolver. A lightweight element tree holds raw attributes and an id map, and `<style>` text is collected.
2. **CSS** (`Css/`). Tokenizer per CSS Syntax 3; parser for rules and declarations, skipping @-rules; selectors (type, `*`, `#id`, `.class`, attribute operators, the 4 combinators, structural pseudo-classes, `:not`). **Our own matcher.** The cascade has a UA sheet, presentation attributes (specificity 0), author rules, inline `style`, and `!important`, ordered by source position.
3. **Computed style** (`Styling/`). The cascade runs top-down, and inheritance uses **computed** values. Units (px, pt, pc, mm, cm, in, em, ex, %) resolve against the right context: font-size, or the nearest viewport for %. Colors per CSS Color 3/4 (named, hex 3/4/6/8, rgb/rgba/hsl/hsla, currentColor). Paint covers none, color, url(#id) and the fallback.
4. **Render tree** (`Rendering/`). Each displayable node is built with resolved geometry, transforms and style. `<use>`/`<symbol>` get shadow instances; `<switch>`, `display`/`visibility`, nested `<svg>` viewports, and viewBox + preserveAspectRatio are handled here.
5. **Geometry** (`Geometry/`). A full path-data parser, with arcs converted to cubics per SVG 1.1 F.6 and every command, relative and implicit form. Shapes become `GraphicsPath`. Also a transform list parser, bounding boxes (fill, stroke, objectBoundingBox) and path length/point-at-length for `textPath` and markers.
6. **Painter** (`Rendering/`, `Paint/`). It walks the render tree onto an SDM `Graphics`.
   - **Fast path:** solid fill or stroke goes directly through `FillPath`/`DrawPath`.
   - **Layer path:** a group with `opacity`, `mask`, `filter`, a non-rectangular `clip-path` or a complex paint is drawn into an offscreen `Bitmap` at device resolution. The bitmap is then composited (premultiplied, through `LockBits`) back onto the parent.
   - Clip paths are applied as antialiased coverage masks; rectangles use `SetClip`.
7. **Paint servers** (`Paint/`). Gradients are evaluated per pixel in user space: linear, and radial with a focal point and `fr`. They support spreadMethod pad/reflect/repeat, gradientUnits, gradientTransform and `href` inheritance. Patterns are rendered as tiles and sampled with the pattern transform. The paint is multiplied with the shape's coverage. This sidesteps SDM's current brush limits (see below).
8. **Stroking**. SDM `Pen` (width, joins, caps, dash) where it is correct, otherwise our own stroker (path → outline) for dash offset, start caps and miter limit. Markers, with orient auto/auto-start-reverse, markerUnits, viewBox and clipping.
9. **Text** (`Text/`). `text`/`tspan`/`textPath`; x/y/dx/dy/rotate lists; text-anchor; baseline-shift; letter/word-spacing; textLength; xml:space; text-decoration; font matching through SDM `FontFamily`. Glyph outlines come from `GraphicsPath.AddString` with per-glyph positioning, then fill/stroke/paint like any path.
10. **Filters** (`Filters/`). Managed premultiplied RGBA float buffers; filter region and units; linearRGB/sRGB. Primitives, in phases:
    - **Phase 1:** feGaussianBlur (3-box approximation per spec), feOffset, feFlood, feMerge, feBlend, feComposite, feColorMatrix, feComponentTransfer.
    - **Phase 2:** feMorphology, feTile, feImage, feConvolveMatrix, feDisplacementMap, feTurbulence.
    - **Phase 3:** feDiffuseLighting, feSpecularLighting.

## External resources: the resolver

The renderer never opens a URL or file itself. Every reference outside the document goes
through a resolver supplied by the host app, and that callback is where the app's
security policy lives.

```csharp
public interface ISvgResourceResolver
{
	// Return a stream with the resource, or null to deny / not found.
	Stream? Resolve(SvgResourceRequest request);
}

public sealed class SvgResourceRequest
{
	public Uri Uri { get; }                 // already resolved against the document's base URI
	public SvgResourceKind Kind { get; }    // Image, SvgDocument, Font, StyleSheet
	public Uri? DocumentUri { get; }        // the document making the request (nested documents)
}

var doc = SvgDocument.Load(stream, new SvgLoadOptions
{
	BaseUri  = new Uri("file:///app/assets/icons/"),
	Resolver = SvgResolvers.FileSystem("/app/assets"),   // null (default) = nothing external
});
```

What it covers: `<image>`, external `<use>`, `<feImage>`, `href` on patterns and gradients,
`url()` in CSS, `@import`, `@font-face`, and `<?xml-stylesheet?>`.

| Built-in resolver | Behaviour |
|---|---|
| none (**default**) | Only `data:` URIs and references inside the document; everything else is skipped |
| `SvgResolvers.FileSystem(root)` | Relative and `file:` paths, only under `root`, after normalising `..` and symlinks |
| `SvgResolvers.Http(allowedHosts, timeout, maxBytes)` | `http(s)` to listed hosts only; size cap and timeout; no redirects to other hosts |
| `SvgResolvers.Combine(...)` | Tries each resolver in turn |
| `SvgResolvers.FromDelegate(req => ...)` | Any custom rule (database, embedded resources, application paths) |

- **Limits:** the renderer applies its own size limits to whatever is returned, and nested SVG documents inherit the resolver.
- **Caching:** results are cached per load, so a resource referenced many times is fetched once.
- **Cycles:** reference loops (`a.svg` → `b.svg` → `a.svg`) are detected and stopped.
- **Failures:** a `null` result or an exception counts as a broken reference. That element is skipped or its fallback is used, and the reason is recorded in `SvgDocument.Warnings`.
- **Timing:** all resolving happens during `Load`/`LoadAsync`, never during `Render`. Rendering then never blocks on I/O and stays thread-safe.

## Scripting: not supported (deliberate)

- `<script>` elements and `on*` event attributes are dropped, `javascript:` URLs are treated as invalid, and `<foreignObject>` is not rendered.
- SMIL animation is not run, so the document renders in its base (non-animated) state.
- When a document contains script, the renderer adds a `ContainsScript` warning, so the app knows the static result may differ from a browser.

Why:
- **Matches the norm.** It is how browsers treat SVG used as an image (`<img>`, CSS backgrounds), and how resvg, librsvg, Inkscape export and ImageMagick behave.
- **Cost.** Scripts would need a JS engine plus a full SVG DOM, CSSOM, events and timers, which is a browser-sized project.
- **Security.** Running uploaded scripts on a server is a security and denial-of-service risk.

SVGs that build their content with script are applications. In a web application they belong client-side, where the browser runs them.

## Security limits (server-side rendering of untrusted SVG)

- **XML:** external DTDs and entities are never resolved (no XXE). Internal entity expansion has a size cap (no "billion laughs").
- **Configurable limits** (`SvgLoadOptions.Limits`, with defaults):
  - maximum file size, element count and nesting depth;
  - maximum `<use>` instance count;
  - maximum canvas and offscreen-layer pixel counts;
  - maximum filter region and blur radius;
  - maximum text length.
- **Over a limit:** the offending subtree is skipped and a warning is recorded. Load and render never throw on hostile input, except on invalid XML.

## SDM gaps found (audit of `4.2`) and how we handle them

| Gap | Handling |
|---|---|
| LockBits/UnlockBits corrupt pixels | **Fixed** |
| `Pen` ignores DashOffset, StartCap, MiterLimit, Transform; Color setter has no effect | Fix in SDM (QA issue) **or** own stroker |
| `LinearGradientBrush` ignores Transform; point constructor wrong for diagonals | Fix in SDM; renderer uses its own gradient shader anyway |
| `PathGradientBrush` centre/focus/wrap ignored | Not used (own radial shader) |
| `TextureBrush` transform moves geometry; no WrapMode | Fix in SDM; renderer samples patterns itself |
| Clip ignores the world transform; `Region` ignores FillMode; aliased | Fix in SDM; renderer uses coverage masks |
| `DrawImage` unreliable under rotation/translation | Fix in SDM; renderer composites images through layers |
| Missing `ResetClip`, `IntersectClip`, `MultiplyTransform`, `Save`/`Restore` | Add to SDM (cheap, GDI+ parity) |
| `GraphicsPath.Widen` corrupts later Béziers; `IsVisible` is a bbox test | Fix in SDM; renderer does not rely on them |

## Testing

- **Unit tests** per component: tokenizer, selectors and specificity, cascade, units, colours, path parser (spec grammar edge cases), transforms, viewBox math, gradient math, filters (known outputs).
- **W3C SVG 1.1 SE suite**: downloaded and cached at test time (never committed); 480×360 render; compared to the reference PNGs.
  - **Metric:** full resolution, per-pixel RGBA distance with an antialiasing tolerance, and a score per test.
  - A committed **baseline file** of passing tests stops regressions.
  - An **HTML report** shows reference, ours and the diff side by side.
- **Own regression SVGs**, authored by us, for SVG 2 features and bugs.

## Work breakdown and parallelization

**Step 0 (me, sequential).**
- Solution skeleton and project files referencing SDM.
- Core contracts: DOM node, computed-style record, render-tree node, `IPaint`, layer/compositor interfaces, and the test harness skeleton.
- Everything else builds against these contracts.

**Then the workstreams run in parallel**, each with unit tests and in its own worktree/branch, merged by me:

| # | Workstream | Depends on |
|---|---|---|
| A | XML loader + DOM + CSS tokenizer/parser/selectors/cascade | contracts |
| B | Units, colours, computed style, inheritance, UA sheet | contracts |
| C | Path parser, shapes, transforms, viewBox, bbox, path metrics | contracts |
| D | Painter, layers/compositor, clip/mask, opacity, gradients, patterns, images | contracts (stubs for A–C) |
| E | Stroker + markers | C |
| F | Text layout | B, C |
| G | Filters | D's layer buffers |
| H | W3C runner, metric, report, CLI tool | contracts |
| I | SDM fixes for the gaps above (one fix branch each) | — |

**Integration loop.** Run the W3C suite, triage the failures by area, then fix rounds (parallel by area).

## Open questions

See the chat message.
