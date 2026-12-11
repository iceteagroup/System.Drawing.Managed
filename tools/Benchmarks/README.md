# SDM benchmarks (BenchmarkDotNet)

Micro benchmarks of the **public API** of System.Drawing.Managed, as an application calls it:

| Class | What it measures |
| --- | --- |
| `GraphicsFillBenchmarks` | `FillRectangle`, `FillEllipse`, `FillPolygon`, gradients, clip, on 32bpp PArgb / Argb and 24bpp bitmaps |
| `GraphicsStrokeBenchmarks` | `DrawLines` (long, short, round-join, dashed), `DrawEllipse`, `DrawBeziers`, path fill and stroke, region union and xor |
| `TextBenchmarks` | `DrawString` (paragraph, short, many), `MeasureString`, `MeasureCharacterRanges`, `GraphicsPath.AddString` |
| `DrawImageBenchmarks` | `DrawImage` down and up scaling and rotation of a 1080p image, per `InterpolationMode` |
| `CodecBenchmarks` | `Image.FromStream` and `Image.Save` of a generated 1920x1080 image: PNG, JPEG, BMP, GIF, TIFF, WebP |
| `SvgBenchmarks` | `SvgDocument.Parse`, `ToBitmap`, `Render`, and `Graphics.DrawImage(SvgImage)` of a small inline document |

They are the BenchmarkDotNet form of the Stopwatch benchmarks in `tests/System.Drawing.Engine.Tests`
(`[Trait("Category", "Benchmark")]`), which stay: those measure engine internals (`Compositor`, `Rasterizer`, `Stroker`)
and assert targets; these measure end to end through `Graphics`, `Bitmap` and `SvgDocument`, with `[MemoryDiagnoser]`
allocation columns. Inputs (images, points, polygons) are generated in `GlobalSetup` from fixed seeds, so runs compare.

## Run

Always in Release (BenchmarkDotNet refuses a Debug build of the benchmarks, and the library would be unoptimized).

```sh
# list
dotnet run -c Release --project tools/Benchmarks -- --list flat

# everything, quick smoke run (one iteration each: checks that every benchmark executes; numbers are not meaningful)
dotnet run -c Release --project tools/Benchmarks -- --filter '*' --job dry

# real measurements of one class or method
dotnet run -c Release --project tools/Benchmarks -- --filter '*GraphicsFillBenchmarks*'
dotnet run -c Release --project tools/Benchmarks -- --filter '*SvgBenchmarks.ToBitmap*' --job short
```

`--filter`, `--job` (dry, short, medium, long), `--exporters`, `--runtimes`, `--memory` and the other BenchmarkDotNet
options work as usual. Results (tables, `--exporters json` files) go to `BenchmarkDotNet.Artifacts/` in the directory you
run from (git-ignored).

### SDK older than the library's newest target

`System.Drawing.Managed.csproj` also targets net11.0. With an SDK that cannot build it (for example a .NET 10 SDK),
restore, build and run fail with NETSDK1045. Pass the target framework to every step:

```sh
dotnet build tools/Benchmarks -c Release -p:TargetFrameworks=net10.0
dotnet run -c Release -p:TargetFrameworks=net10.0 --no-build --project tools/Benchmarks -- --filter '*' --job dry
```

The benchmark processes BenchmarkDotNet generates get the same property automatically (`Program.cs`); a `--job` option is
read there so that the property survives it.

## Compare against a baseline

1. Measure the baseline revision (a branch or tag checked out in a second worktree is the easiest) with the JSON exporter
   and a fixed artifacts folder:

   ```sh
   git worktree add ../sdm-baseline <baseline-commit>
   cd ../sdm-baseline
   dotnet run -c Release --project tools/Benchmarks -- --filter '*' --exporters json --artifacts /tmp/bench-base
   ```

   (The baseline needs `tools/Benchmarks`; copy the folder over when the baseline predates it.)

2. Measure the change the same way, on the same machine, with nothing else running:

   ```sh
   cd ../System.Drawing.Managed
   dotnet run -c Release --project tools/Benchmarks -- --filter '*' --exporters json --artifacts /tmp/bench-diff
   ```

3. Compare with `ResultsComparer` from [dotnet/performance](https://github.com/dotnet/performance)
   (`src/tools/ResultsComparer`):

   ```sh
   git clone https://github.com/dotnet/performance
   dotnet run -c Release --project performance/src/tools/ResultsComparer -- \
       --base /tmp/bench-base/results --diff /tmp/bench-diff/results --threshold 5% --xml /tmp/bench-compare.xml
   ```

   It lists the benchmarks that got slower or faster by more than the threshold (statistical test on the raw
   measurements) and the geometric mean of the ratios. The JSON files hold the allocation numbers too (`Memory.BytesAllocatedPerOperation`).

For a quick A/B of two builds in one run, BenchmarkDotNet's own `--statisticalTest 5%` with `--runtimes` or `--coreRun`
also works when the two builds are runtimes; for library changes the two-run flow above is the one to use.
