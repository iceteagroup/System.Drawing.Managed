# System.Drawing.Managed in the browser (WebAssembly)

SDM is managed code only, so it runs unchanged on .NET's WebAssembly target. This sample runs the same 13 scenarios
(drawing, text, PNG and JPEG codecs, resize, rotate, three of the SVG samples, an EMF+ metafile) on native .NET and in
headless Chromium, in both WebAssembly modes:

- **Interpreter** (`dotnet publish`): the IL runs in Mono's interpreter, compiled to WebAssembly.
- **AOT** (`dotnet publish -p:RunAOTCompilation=true`): the IL is compiled ahead of time through LLVM into WebAssembly.

Each tile of the page shows the image SDM drew in the browser, the median time per operation, the native time and
whether the pixels are identical to the native output.

![SDM running in Chromium as WebAssembly (AOT)](results/screen-aot.png)

## Results

Headless Chromium on a 4-core Linux cloud VM, .NET 11, WebAssembly SIMD on, one thread. Native: the same code on the
same machine, one thread (`DisableParallelRendering`), fully optimized JIT (`DOTNET_TieredCompilation=0`).

| Scenario | Native | WebAssembly AOT | WebAssembly interpreter |
|---|---:|---:|---:|
| Draw scene 800x600 | 4.2 ms | 6.6 ms (1.6×) | 42 ms (10.1×) |
| Draw text (60 lines) | 1.8 ms | 4.7 ms (2.6×) | 36 ms (20.2×) |
| Fill 1000 rectangles | 0.8 ms | 1.7 ms (2.0×) | 12 ms (14.0×) |
| Encode PNG 2000x1500 | 35 ms | 149 ms (4.2×) | 2035 ms (57.8×) |
| Decode PNG 2000x1500 | 34 ms | 64 ms (1.9×) | 316 ms (9.2×) |
| Encode JPEG 2000x1500 | 14 ms | 60 ms (4.2×) | 689 ms (48.7×) |
| Decode JPEG 2000x1500 | 12 ms | 52 ms (4.3×) | 221 ms (18.2×) |
| Resize 2000x1500 to 400x300 bicubic | 11 ms | 22 ms (2.0×) | 211 ms (19.3×) |
| Rotate 2000x1500 by 30 degrees | 32 ms | 103 ms (3.2×) | 570 ms (17.7×) |
| SVG 2-mandala at 800x600 | 24 ms | 49 ms (2.0×) | 420 ms (17.5×) |
| SVG 3-dashboard at 800x600 | 35 ms | 57 ms (1.6×) | 576 ms (16.6×) |
| SVG 4-stress at 800x600 | 229 ms | 406 ms (1.8×) | 3415 ms (14.9×) |
| Metafile record and play | 2.0 ms | 5.2 ms (2.6×) | 33 ms (16.3×) |
| **Total** | **436 ms** | **979 ms (2.2×)** | **8576 ms (19.7×)** |

| | Download (brotli) |
|---|---:|
| Interpreter build, whole app | 4.1 MB |
| AOT build, whole app | 7.2 MB |
| of which System.Drawing.Managed | 1.3 MB (interpreter), 1.0 MB (AOT) |

- **Everything runs** with no change to SDM: no native libraries, and the parallel rendering falls back to one thread
  by itself (the browser reports one processor).
- **Same pixels:** the interpreter draws exactly the native pixels. AOT does too, except the mandala SVG: 2 of
  480,000 pixels differ by 1 in one channel, from floating-point rounding of the LLVM-compiled code.
- **Fonts:** the browser has no system fonts. SDM's embedded Liberation Sans is always there; apps load their own fonts
  with `FontRegistry.AddMemoryFont`. The sample maps the SVGs' DejaVu Sans to Liberation Sans in both runs.
- **Speed:** AOT is about 2× native overall: drawing and vector work about 1.6–2.5×, the codecs up to about 4×. The interpreter is about 20× native (up to
  58× for PNG encoding): usable for light drawing only.

## Running it

```bash
dotnet workload install wasm-tools
samples/wasm/run.sh
```

Needs the .NET 11 SDK, Node with Playwright and its Chromium (`NODE_PATH` pointing at the global modules if Playwright
is installed globally) and Python 3. Writes the timings and the screenshots into `samples/wasm/out/`. The AOT publish
takes a few minutes.

| Path | What |
|---|---|
| `shared/Scenarios.cs` | The scenarios, run by both projects |
| `native/` | The native baseline (console) |
| `web/` | The WebAssembly app (`Microsoft.NET.Sdk.WebAssembly`) and its page |
| `runbrowser.js` | Opens the page in headless Chromium, saves the log and a screenshot |
| `results/` | The screenshots of the run above |
