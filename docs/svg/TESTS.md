# SVG renderer tests

`System.Drawing.Svg.Tests` holds the unit tests of every component and the W3C SVG 1.1
conformance runner. `tools/SvgRender` is a small CLI that reuses the same harness.

## Setup

```sh
export PATH=$HOME/.dotnet:$PATH
dotnet build tests/System.Drawing.Svg.Tests          # or let dotnet test build the references
```

Both projects reference `System.Drawing.Managed.csproj` (the renderer is part of SDM). The test
assembly is signed with `itg-public.snk`, and SDM grants it access to its internals
(`InternalsVisibleTo` in `Properties/AssemblyInfo.cs`). When SDM is prebuilt, pass
`-p:BuildProjectReferences=false` to the commands below.

## Unit tests

```sh
dotnet test tests/System.Drawing.Svg.Tests                                         # everything
dotnet test tests/System.Drawing.Svg.Tests --filter "FullyQualifiedName~Css"       # one area
dotnet test tests/System.Drawing.Svg.Tests --filter "FullyQualifiedName!~W3CSuiteTests"   # all but the W3C run
```

Tests live in `tests/System.Drawing.Svg.Tests/<Area>/`, namespace `System.Drawing.Svg.Tests.<Area>`.

## W3C conformance tests

```sh
dotnet test tests/System.Drawing.Svg.Tests --filter "FullyQualifiedName~W3CSuiteTests"
```

- **Suite.** On first use the W3C SVG 1.1 Second Edition suite is downloaded from
  `https://www.w3.org/Graphics/SVG/Test/20110816/archives/W3C_SVG_11_TestSuite.tar.gz`, its
  SHA-256 is checked against the value pinned in `Infrastructure/W3CSuite.cs`, and `svg/`, `png/`,
  `images/` and `resources/` are extracted (managed code only) into `tests/.cache/w3c/`
  (git-ignored). Set `SVG_W3C_DIR` to use an already extracted folder instead. Test discovery
  enumerates the suite, so the download can also happen when you run other tests.
- **Scope.** Out-of-scope tests (animation, interactivity, scripting and DOM, SVG fonts, color
  profiles…) are listed, each with its reason, in `Infrastructure/W3CExclusions.cs`. Everything
  else is one row of the `W3CSuiteTests.W3C` theory.
- **Rendering.** `SvgDocument.Load(path, options)` with a `SvgResolvers.FileSystem` resolver
  rooted at the suite folder (so `../images/…` and `../resources/…` work), then
  `ToBitmap(480, 360)` on white, like the reference PNGs. `.svgz` files are decompressed by the
  harness. Each test runs on its own thread with a 10 s timeout (`SVG_W3C_TIMEOUT=<seconds>` to
  change it); an exception is recorded as **crash**, an overrun as **timeout** (the thread is
  abandoned), and the run goes on. A stack overflow still ends the process: .NET cannot catch it.
- **Metric** (`Infrastructure/ImageComparer.cs`). Both images are flattened over white
  (premultiplied). The distance of two pixels is their largest R/G/B difference. A pixel
  *differs* when its distance is above 32 and the antialiasing tolerance does not excuse it: the
  reference pixel must find a pixel within 32 in the 3×3 neighbourhood of our image, and our pixel
  must find one in the 3×3 neighbourhood of the reference. One-pixel edge shifts are therefore
  free, but a thin line present in only one image is not. The **score** is the percentage of
  differing pixels; the **text-free score** ignores the bottom 60 rows, where the tests draw
  their revision text.
- **Status.** *pass* when the text-free score is ≤ 1 %, *fail* otherwise, or *crash*, *timeout*,
  *error* (harness problem such as a missing reference).
- **Baseline.** `Conformance/w3c-baseline.txt` (committed) lists `<test> <max score>`. Only those
  tests can fail the run: a listed test fails when it crashes, times out or scores above its
  maximum. Other tests are reported, never failed. To update it:

  ```sh
  SVG_UPDATE_BASELINE=1 dotnet test tests/System.Drawing.Svg.Tests --filter "FullyQualifiedName~W3CSuiteTests"
  ```

  This only adds tests that pass (with their score plus a 0.05 margin) and tightens the maximum
  of listed tests that improved; it never removes a test or raises a maximum. Review the diff
  before committing it.

### Report

After the W3C run, `tests/output/w3c/` (git-ignored) holds:

- `index.html`: self-contained report (relative links, inline script). Per test: reference,
  ours and diff heat map, score, text-free score, baseline, status, error and warnings. Filters
  by category prefix, status, regressions and name; totals per category; the excluded tests.
  Heat map colors: grey = equal, light yellow = small difference, orange = excused by the
  antialiasing tolerance, red = differing, magenta = outside the other image.
- `summary.json`: the same data for scripts and dashboards.
- `images/`: `<test>.ref.png`, `<test>.ours.png`, `<test>.diff.png`.

A filtered run (for example `--filter "DisplayName~shapes-"`) writes a report for those tests only.

## SvgRender CLI

```sh
dotnet run --project tools/SvgRender -- render in.svg out.png [--width N] [--height N] [--background white] [--dpi 96] [--allow-files <root>]
dotnet run --project tools/SvgRender -- w3c <suiteDir|-> <outDir> [--timeout 10] [--parallel N] [--baseline tests/System.Drawing.Svg.Tests/Conformance/w3c-baseline.txt] [--filter shapes-]
dotnet run --project tools/SvgRender -- compare reference.png ours.png [diff.png] [--threshold 32]
dotnet run --project tools/SvgRender -c Release -- bench in.svg [--width N] [--height N] [--iterations 10] [--warmup 40]
```

- `render` prints the document warnings; external files are only read under `--allow-files`.
- `w3c` runs the in-scope suite in parallel and writes the same report as the tests (`-` uses
  `SVG_W3C_DIR` or the cached download). It exits with 1 when a baseline test regressed.
- `compare` prints the score of the second image against the first, with the same metric.

The CLI links the sources of `tests/System.Drawing.Svg.Tests/Infrastructure/` instead of
duplicating them.

## Licence of the W3C suite

The W3C SVG 1.1 test suite and its reference images are © W3C® (MIT, ERCIM, Keio, Beihang),
distributed under the W3C test suite licence. They are **downloaded at test time and never
committed** to the repository, and nothing derived from them (renders, diffs, reports) is
committed or published either: `tests/.cache/` and `tests/output/` are git-ignored. See also
`docs/svg/CLEAN-ROOM-NOTES.md`.

## Samples

`samples/` holds four complex sample SVGs and `samples/compare.js`, which renders them (or any folder of SVGs) with
Chrome and with SvgRender and writes a scored side-by-side report. See `samples/README.md`.
