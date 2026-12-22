# SVG samples

Four complex SVGs written for this project (no third-party content), each stressing a different part of the
renderer, plus a script that compares our rendering with Chrome's.

| File | Exercises |
|---|---|
| `svg/1-poster.svg` | Linear/radial gradients with a focal point, Gaussian-blur glow, a mirrored `<use>` under a luminance mask, a rotated pattern, markers, `textPath`, a rounded clip |
| `svg/2-mandala.svg` | 60 rotated `<use>` copies, `spreadMethod` reflect/repeat, 7,200-point polylines, an even-odd star polygon, dashes with offsets, `hsl()` colours, a clipped grid |
| `svg/3-dashboard.svg` | A `<style>` sheet (`:nth-child`, attribute selectors, `!important`, `font` shorthand), a drop-shadow filter chain, `<symbol>` icons with `currentColor`, arcs, a hatch pattern, `tspan`s |
| `svg/4-stress.svg` (0.9 MB) | `feTurbulence`, 1,500 polygons, an 8,191-element fractal tree inside nested clip paths, a mask vignette, group opacity, line joins |

`generate.py` regenerates them byte-for-byte (fixed random seeds): `python3 samples/generate.py`.

## Comparing with Chrome

```
node samples/compare.js [svgDir] [outDir] [--threshold N] [--iterations N]
```

Defaults to `samples/svg`, `samples/output` (git-ignored) and 9 timing iterations (`0` skips timing). For each SVG it:

1. screenshots it in headless Chromium through Playwright, inlined in a white page at the SVG's size;
2. renders it with `tools/SvgRender` (which references `System.Drawing.Managed.csproj`) (built in Release on first use) at the same size on white;
3. scores ours against Chrome with `SvgRender compare` — the W3C runner's metric (threshold 32, 3×3
   anti-aliasing tolerance) — and writes a diff heat map (yellow within tolerance, red differs);
4. times both renderers in-process (below);
5. writes `index.html` with the scores, the timings and the three images per sample.

Point it at any folder of SVGs to compare other files. Requirements: the .NET 10 SDK (`dotnet` on the `PATH`) and the .NET 8 runtime, Node, and the `playwright`
package with its Chromium (`npm i playwright && npx playwright install chromium`, or a pre-installed one).
SvgRender reads external files only when asked, so samples must be self-contained.

### Timing method

Both sides are measured in-process after warm-up, as the median of N runs, so neither .NET start-up nor browser
start-up is included:

- **Ours:** `SvgRender bench <file>` — `SvgDocument.Load` from memory (parse + CSS cascade), then `Render` onto a
  cleared 32bpp `Bitmap`, after at least 40 warm-up renders and 2 s (so the tiered JIT has promoted the hot paths;
  with 2-10 warm-up renders the medians still included unoptimized code). It also reports the first render in a
  fresh process (JIT compilation included). `compare.js` rebuilds `tools/SvgRender` (incremental) before timing.
- **Chrome:** the SVG as an `<img>` from a fresh blob URL; `decode()` is the parse time, then `drawImage` onto a CPU
  canvas (`willReadFrequently`) plus a 1-pixel `getImageData`, which forces the full software rasterization. The
  canvas output was checked to be identical to the screenshot.

Chrome's "parse" (image decode) does more than ours (it builds a full DOM and style), so compare render times.

## Results

Measured one after the other on the same machine (Release, 800×600, this cloud container, load about 2), all with
the warm-up above:

| Sample | Differing | Render 4.2 | Render engine, phase 1 | Render now | Chrome | Now / Chrome |
|---|---|---|---|---|---|---|
| 1-poster | 0.61 % | 167 ms | 98 ms | 30 ms | 16 ms | 1.9× |
| 2-mandala | 1.16 % | 134 ms | 49 ms | 15 ms | 11 ms | 1.4× |
| 3-dashboard | 0.21 % | 119 ms | 80 ms | 24 ms | 13 ms | 1.9× |
| 4-stress | 0.56 % | 683 ms | 268 ms | 112 ms | 94 ms | 1.2× |

"Phase 1" is the clean-room engine with the renderer's browser-like settings (exact-area antialiasing, kerning,
PNG gamma); "now" adds the renderer work on the engine: gradients and patterns as engine paint sources (no coverage
layers), 8-bit premultiplied layers sized to the visible content, and filters on pooled buffers with integer box
blurs, alpha-only blurs of colourless inputs, sources read straight from the layer and filter layers limited to the
visible area plus the filter's reach.

Most of the remaining pixel difference is anti-aliasing and text rasterization.

Where our render time goes now (warm, exclusive per phase): poster: blur 5 ms, gradient and pattern fills 4 ms,
clip/mask coverage 3 ms; dashboard: blur 4 ms, filter layer conversions 6 ms (linearRGB in and out), merge 2 ms;
stress: element traversal 27 ms, 4,098 gradient-filled polygons 24 ms, strokes 16 ms, feTurbulence 15 ms.

## WebAssembly

`wasm/` runs SDM in the browser (WebAssembly, interpreter and AOT) against native .NET, on the same scenarios and three
of these SVGs; see [wasm/README.md](wasm/README.md).
