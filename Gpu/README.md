<p align="center">
<picture><source media="(prefers-color-scheme: dark)" srcset="images/banner-dark.svg"><img src="images/banner-light.svg" alt="SystemDrawing-NT: your drawing code, now on the GPU. Blur, shadow, resize and rotation, on the GPU where your computer gains and on the CPU where it doesn't." width="100%"></picture>
</p>

# IceTeaGroup.SystemDrawing-NT.Gpu

Optional GPU acceleration for [System.Drawing.Managed](../README.md) (SDM). One line turns it on, and the drawing code
stays the same:

```csharp
using System.Drawing;

GpuAcceleration.Mode = GpuMode.Auto;
```

From then on, SDM times large operations on the CPU and on the GPU of the computer it runs on, and uses the GPU only
where it is faster. Without a usable GPU nothing changes and nothing throws.

SDM itself stays fully managed: the native library ([wgpu-native](https://github.com/gfx-rs/wgpu-native)) comes only with
this package.

## What it accelerates

![The accelerated operations: Gaussian blur, drop shadow, resize, and rotate and skew.](images/operations.png)

| Operation | Runs on the GPU when | Always on the CPU |
|---|---|---|
| `ImageEffects.GaussianBlur` | the radius is about 2 to 135 pixels | smaller and larger radii |
| `ImageEffects.DropShadow` | the same, for the blur of the shadow | the shape itself and the blending |
| `DrawImage`, scaled | `Bicubic` or `HighQualityBicubic`; `HighQualityBilinear` when it reduces | the other interpolation modes, reductions to an eighth or less |
| `DrawImage`, rotated or skewed | also `Bilinear` | nearest neighbour |

Everything else, such as shapes, text, gradients, SVG and codecs, is not affected, unless you ask for
[whole pictures](#whole-pictures). Neither are areas below 65,536 pixels
(256 x 256), which take less time than a trip to the GPU, and `DrawImage` calls with a wrap mode that repeats the image.

## How it decides

![Your code calls SDM as always. For every large operation the package compares the expected CPU and GPU time on this computer, copies included, and picks the GPU or the CPU. Every measured time improves the next choice.](images/how-it-works.png)

GPUs and CPUs differ too much for a fixed rule, and only a measurement on the computer itself can tell. So the package
does this:

1. **Measure.** When the GPU starts, it times every kind of operation once on the CPU and once on the GPU, and the
   copies between them. With the start of the GPU this takes a few seconds, in the background. The results are saved, so
   later processes on the computer skip it.
2. **Predict.** For each operation it works out the time both would take, from the number of pixels, the filter and the
   bytes to copy. It chooses the GPU only when the CPU would take at least 25 % longer.
3. **Learn.** It times the real operations too, and corrects the predictions for each kind and size. If the
   GPU turns out slower than expected, for example because it ran out of memory, the CPU takes over. The slower one
   gets another try now and then, less and less often, so a wrong prediction does not last.

An operation also goes to the CPU when the GPU is busy with another thread: nothing waits in line.

### An example

A small, old graphics card: an AMD Radeon Pro WX 2100 (2 GB) next to an Intel Core i7-8700K (6 cores) on Windows 11.
Times in milliseconds, measured in December 2026 on the CPU and as the package decides (median of three runs):

| Operation | Size | .NET 10: CPU | With the package | | .NET Framework 4.8, 32 bit: CPU | With the package | |
|---|---|--:|--:|--:|--:|--:|--:|
| Rotate, high-quality bicubic | 1920 x 1080 | 7.9 | 6.7 | same | 184.9 | **14.1** | 13.1x |
| Rotate, high-quality bicubic | 3840 x 2160 | 26.7 | 26.8 | same | 743.9 | **50.3** | 14.8x |
| Gaussian blur, radius 12 | 1920 x 1080 | 3.4 | 3.4 | same | 69.7 | **16.1** | 4.3x |
| Gaussian blur, radius 12 | 3840 x 2160 | 14.9 | 15.2 | same | 242.3 | **74.9** | 3.2x |
| Enlarge 2x, high-quality bicubic | 3840 x 2160 | 23.7 | 23.3 | same | 184.0 | **60.0** | 3.1x |
| Drop shadow, radius 12 | 3840 x 2160 | 39.1 | 33.7 | same | 138.5 | 140.5 | same |
| Rotate, bilinear | 3840 x 2160 | 16.1 | 16.1 | same | 50.5 | 53.6 | same |

Bold times ran on the GPU. "Same" means no gain from the GPU: small differences there vary from run to run.

On .NET 10, SDM makes full use of the processor's vector instructions, and this processor is faster than this small card
for all of these operations, so the package leaves them on the CPU. .NET Framework gives SDM only a small part of those
instructions, and there even this card is worth it. A faster card can win on .NET 10 too: the package measures it on
each computer.

An Apple M1 (Mac mini, macOS 27, .NET 10) is close: its GPU does a 4K bicubic rotation in 21.2 ms, against 32.0 ms on the
CPU, and the package leaves the rest to the CPU. With saved results the GPU is ready there in 0.03 seconds.

## Whole pictures

`GpuMode.Auto` sends single operations to the GPU, and every one pays for the copies there and back. `GpuMode.Full` also
sends the drawing itself:

```csharp
GpuAcceleration.Mode = GpuMode.Full;
```

The GPU draws antialiased rectangles, rounded rectangles, ellipses and straight lines itself, and their glows
(`Graphics.BlurRadius`). SDM works out the edges of other paths, the clip and the glyphs on the CPU. The GPU does all
colours, gradients, blending, images and blurs, for all shapes of a picture together. The pixels stay there until something reads them: `LockBits`,
`GetPixel`, `Save`, or drawing the bitmap into one that is in memory. A bitmap drawn into another one on the GPU, such as
a layer, is not copied back at all. `ImageEffects.ApplyOpacityMask` on all of a layer leaves it there too, and so do
`ImageEffects.DrawGlass` and `ImageEffects.MeasureBrightness`, which only copies one number back. A bitmap in memory that is drawn repeatedly, such as a photo, gets a copy on the GPU until
it changes, is disposed, or 256 MB of others were drawn after it. A `Bitmap` over your own memory (`scan0`) is complete after `Graphics.Flush` and
`Graphics.Dispose`. `Graphics.Flush(FlushIntention.Sync)` waits until the GPU has drawn everything, and leaves the pixels there.

It is never chosen for you, because it does not measure. On an Apple M1 at 1920 x 1080 it drew 15 animated games and
effects in less time than the CPU, all of them, from 1.2 to 7.9 times as fast: many shapes, glows and gradients, kept on the
GPU. With the pixels read back after every frame, a data grid full of text took longer than on the CPU (2.5 ms against
1.6 ms), and large photos took less: a fifth of the time to rotate them, a quarter to a third with a shadow, and 60% to
enlarge them. Time your application with both settings.

Compared with other libraries on the graphics card, measured on January 1, 2027:

| SDM with `GpuMode.Full` against | Windows PC, Radeon Pro WX 2100 | Mac mini, Apple M1 |
|---|--:|--:|
| SkiaSharp, 15 animated demos at 1920 x 1080 | **15 of 15** | **14 of 15** |
| SkiaSharp, drawing tests, picture kept on the GPU | **49 of 69** | **66 of 69** |
| SkiaSharp, drawing tests, picture copied back | **67 of 69** | **64 of 69** |
| ProGPU, drawing tests, picture kept on the GPU | **63 of 64** | **68 of 68** |
| ProGPU, drawing tests, picture copied back | **66 of 66** | **68 of 68** |

The numbers count the tests in which SDM is more than 5% faster. SkiaSharp's short times on the Radeon vary from run to
run: against its fastest run, 49 of 69 becomes 40 of 69. The tests draw the same scene repeatedly, and SDM reuses shapes
that are drawn again in the same place. [SDM-Benchmarks](https://github.com/iceteagroup/sdm-benchmarks) has the code and every result.

These stay on the CPU:

- Bitmaps with a clip or a size below 65,536 pixels (256 x 256), and bitmaps above 64 million pixels (16 million with `GpuMode.Auto`).
- Pixel formats other than `Format32bppPArgb`, `Format32bppArgb` and `Format32bppRgb`.
- A bitmap that is read again and again while one `Graphics` draws into it, after the fifth time. Reads after
  at least 16 drawing calls, or after drawing twice the pixels of the bitmap (glows count more), do not count.

The pixels differ from the CPU's by about 1 of 255 levels for every translucent shape that covers them. The antialiased
edges of the shapes that the GPU draws itself can differ by more: it calculates the covered area of a pixel, and the CPU
counts samples. Blurs are calculated on a reduced picture and differ by up to 4 levels, or by up to 10 where opaque pixels
reach a transparent edge of the blurred area. If the GPU fails,
what it has drawn since the pixels were last read is lost, as when a window loses its surface: the bitmap has the pixels
from before, and from then on the CPU draws.

## Up to the screen

A toolkit that shows a `Bitmap` in a window can leave its pixels on the GPU all the way (`System.Drawing.Imaging`):

```csharp
using WindowPresenter presenter = WindowPresenter.ForMetalLayer(layer, opaque: true);
if (presenter.TryPresent(bitmap) != PresentResult.Shown)
{
    // The pixels are in memory: show them as without a GPU.
}
```

`WindowPresenter` is part of SystemDrawing-NT, so the toolkit needs no reference to this package: without it nothing is
ever `Shown`. `TryMovePixels` scrolls a part of the bitmap there. `PixelsLost` means that the GPU failed and the bitmap
has to be drawn again, and `NotVisible` to present it again when the window can be seen. It works on a `CAMetalLayer` of
macOS, a window of Windows or X11 and a surface of Wayland. A `Bitmap` over your own memory keeps its pixels on the GPU too,
from the first `CanPresent` or `TryPresent` with it: from then on, `LockBits` brings them to that memory.

`GpuMode.Auto` still decides for every operation. The result of a blur, or of an image drawn on a bitmap that a window
shows, then stays on the GPU until something reads it; where that happens every time, it is copied at once, as before.

## Settings

`GpuAcceleration.Mode` applies to the process, `SetGpuMode` to one `Graphics`:

```csharp
using Graphics g = Graphics.FromImage(target);
g.SetGpuMode(GpuMode.Auto);
g.InterpolationMode = InterpolationMode.HighQualityBicubic;
g.RotateTransform(5);
g.DrawImage(photo, new Rectangle(0, 0, 3000, 2000));
```

| Process | `Graphics` | Result |
|---|---|---|
| `Default` | `Default` | CPU |
| `Default` | `Auto` | the faster one |
| `Auto` | `Default` or `Auto` | the faster one |
| `Auto` | `Off` | CPU |
| `Default` or `Auto` | `Full` | whole pictures on the GPU |
| `Full` | `Default` or `Full` | whole pictures on the GPU |
| `Full` | `Auto` | the faster one |
| `Off` | any | CPU |

`GpuMode.Off` for the process is final, so an application or its administrator can always rule out the GPU.

`ImageEffects.GaussianBlur` works on a `Bitmap` and has no `Graphics`. It follows the process setting, or takes its own:

```csharp
GpuAcceleration.GaussianBlur(photo, new Rectangle(0, 0, 3840, 2160), 24, BlurEdgeMode.Duplicate, GpuMode.Auto);
```

### When it starts

Setting `GpuAcceleration.Mode` to `Auto` or `Full` starts the GPU and the measurement. If only a `Graphics` is set to one of them, the
first one does. Either way it happens once in the process, on a background thread: the call returns at once, and the CPU
does the work until the GPU is ready.

The first process on a computer compiles all shaders and measures. It saves the results in a small file for each user,
next to SDM's font index: `%LOCALAPPDATA%\SystemDrawing-NT` on Windows, `~/Library/Caches/SystemDrawing-NT` on macOS,
`$XDG_CACHE_HOME/systemdrawing-nt` (else `~/.cache/systemdrawing-nt`) on Linux. Later processes read the file and only
open the GPU: 0.4 seconds instead of 3 to 4 on the computer of the table above. They compile a shader when an operation
first needs it, also in the background: the CPU does the work until it is ready.

The results are measured again after a week, and when the GPU, its driver, the operating system, .NET or the package
changes. Without a writable folder every process measures. The AppContext switch
`System.Drawing.Managed.DisableGpuSpeedCache` (`true`) turns the file off.

A benchmark can wait for everything, shaders included:

```csharp
GpuAcceleration.Mode = GpuMode.Auto;
bool ready = GpuAcceleration.WarmUp();       // Up to a few seconds; false when the CPU does all the work.
Console.WriteLine(GpuAcceleration.Status);   // The GPU, what it does faster, and why the CPU did the last one.
```

`Status` is one line of text for logs. Its wording can change between versions.

## What you can rely on

- **The same pictures.** The shaders run SDM's own algorithms. Their pixels differ from the CPU's by at most 1 of 255
  levels per channel; edges, clipping and blending are always computed by SDM. (For `GpuMode.Full` see
  [above](#whole-pictures), also for the next point.)
- **All or nothing.** The bitmap changes only after the GPU has delivered the complete result. If the driver
  fails or resets halfway, the CPU does that operation from the start, and the GPU stays off for the rest of the process.
- **Thread-safe.** Any number of threads can draw at the same time.
- **Quiet when idle.** The GPU memory is released after ten seconds without work, except that of pictures whose pixels are there.

## Requirements

| | |
|---|---|
| Frameworks | .NET 8 and later, .NET Framework 4.8 |
| Windows | x64, x86 and Arm64, with a Direct3D 12 GPU |
| Linux | x64 and Arm64 with glibc, with a Vulkan GPU |
| macOS | Apple silicon and Intel, with Metal |
| Elsewhere | Android, iOS and the browser: the CPU does the work |

Software renderers (WARP, llvmpipe) do not count as GPUs. The package always has exactly the version of
`IceTeaGroup.SystemDrawing-NT` it was built with.

## Build and test

```bash
dotnet build Gpu -c Release                          # The assembly, for net8.0 and net48
dotnet build Gpu -t:FetchWgpuNative -f net8.0        # The native libraries, checked against SHA-256 hashes
dotnet test tests/System.Drawing.Gpu.Tests           # Also runs on a software renderer
tests/System.Drawing.Package.Tests/build.sh          # Packs both packages and builds applications with them
```

To see what your own computer gains, run the console application of the package tests with the argument `bench`: it
prints the times with and without the package.

| Folder | |
|---|---|
| `GpuAcceleration.cs`, `GpuMode.cs`, `GpuGraphicsExtensions.cs` | The public API |
| `Engine/GpuEngine.cs` | The entry point: settings, start, admission, fallback |
| `Engine/GpuSpeed.cs`, `Engine/GpuWork.cs` | The measurements and the choice |
| `Engine/GpuSpeedCache.cs` | The file with the measurements |
| `Engine/GpuOperations.cs`, `Shaders/` | The operations and their compute shaders (WGSL) |
| `Engine/GpuPicture*.cs`, `Engine/GpuRecording.cs`, `Shaders/picture.wgsl`, `Shaders/soften.wgsl` | Whole pictures |
| `Engine/GpuSurface.cs`, `Engine/GpuDevice.Surfaces.cs` | Windows |
| `Engine/GpuDevice*.cs`, `Engine/Wgpu.cs` | The device and the native calls |

SDM knows only the internal class `System.Drawing.Engine.PixelAccelerator`. While this package is not in use, that is one
check for each operation.

## License

[MIT](../LICENSE.txt). wgpu-native is licensed under MIT or Apache 2.0: [LICENSE-wgpu-native.txt](LICENSE-wgpu-native.txt).
