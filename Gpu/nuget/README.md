![SystemDrawing-NT: your drawing code, now on the GPU. Blur, shadow, resize and rotation, on the GPU where your computer gains and on the CPU where it doesn't.](https://raw.githubusercontent.com/iceteagroup/System.Drawing.Managed/main/Gpu/images/banner-dark.svg)

# IceTeaGroup.SystemDrawing-NT.Gpu

**Optional GPU acceleration for [IceTeaGroup.SystemDrawing-NT](https://www.nuget.org/packages/IceTeaGroup.SystemDrawing-NT).**
One line turns it on, and your System.Drawing code stays the same:

```csharp
using System.Drawing;

GpuAcceleration.Mode = GpuMode.Auto;
```

- **Faster or unchanged.** The package times your computer's CPU and GPU, keeps learning while the application runs, and
  uses the GPU only where it wins, with the copies there and back included.
- **The same pictures.** The shaders run the same algorithms as the CPU. Their pixels differ by at most 1 of 255 levels
  per channel.
- **Safe to deploy everywhere.** Without a usable GPU, on a busy one, or after a driver failure, the CPU does the work.
  Nothing throws, and GpuAcceleration.Status says what happened.
- **Opt-in.** SystemDrawing-NT itself stays fully managed. The native library comes only with this package.

## What it accelerates

![The accelerated operations: Gaussian blur, drop shadow, resize, and rotate and skew.](https://raw.githubusercontent.com/iceteagroup/System.Drawing.Managed/main/Gpu/images/operations.png)

| Operation | API |
|---|---|
| Gaussian blur | ImageEffects.GaussianBlur |
| Drop shadow | ImageEffects.DropShadow |
| Resize | Graphics.DrawImage with Bicubic or HighQualityBicubic |
| Rotate and skew | Graphics.DrawImage with a transform, also with Bilinear |

It is made for large pictures. Small ones stay on the CPU, which finishes them before a GPU could start.

## How it decides

![Your code calls SystemDrawing-NT as always. For every large operation the package compares the expected CPU and GPU time on this computer, copies included, and picks the GPU or the CPU. Every measured time improves the next choice.](https://raw.githubusercontent.com/iceteagroup/System.Drawing.Managed/main/Gpu/images/how-it-works.png)

Even a small, old card can be worth it. An AMD Radeon Pro WX 2100 (2 GB) next to a Core i7-8700K, on Windows 11 with
.NET 10:

| 3840 x 2160 pixels | CPU | With this package | |
|---|--:|--:|--:|
| Rotate, high-quality bicubic | 183 ms | 36 ms | 5.1x |
| Gaussian blur, radius 12 | 176 ms | 77 ms | 2.3x |
| Drop shadow, enlarge, bilinear rotation | | | stay on the CPU, same speed |

On .NET Framework 4.8 in a 32-bit process, the same rotation is 17.5 times faster and the same blur 5.4 times.

## Fine control

For one Graphics instead of the whole process:

```csharp
using Graphics g = Graphics.FromImage(target);
g.SetGpuMode(GpuMode.Auto);
g.InterpolationMode = InterpolationMode.HighQualityBicubic;
g.RotateTransform(5);
g.DrawImage(photo, new Rectangle(0, 0, 3000, 2000));
```

For one blur:

```csharp
GpuAcceleration.GaussianBlur(photo, new Rectangle(0, 0, 3840, 2160), 24, BlurEdgeMode.Duplicate, GpuMode.Auto);
```

The first Auto setting starts and measures the GPU, once in the process and in the background: the call returns at once,
and the CPU does the work for the few seconds it takes. The results are saved in a small file for each user, so later
processes start much faster; they measure again after a week, or when the GPU, its driver, .NET or the package changes.
To wait for the start and see what it found:

```csharp
bool ready = GpuAcceleration.WarmUp();
Console.WriteLine(GpuAcceleration.Status);
```

GpuAcceleration.Mode = GpuMode.Off rules out the GPU for the whole process, whatever a Graphics asks for.

## Requirements

- .NET 8 or later, or .NET Framework 4.8
- Windows x64, x86 or Arm64 with a Direct3D 12 GPU
- Linux x64 or Arm64 (glibc) with a Vulkan GPU
- Elsewhere (macOS, mobile, browser) the package installs, and the CPU does the work

Use the same version as IceTeaGroup.SystemDrawing-NT: the two are built and released together.

[Source and details](https://github.com/iceteagroup/System.Drawing.Managed/tree/main/Gpu) ·
[Documentation](https://systemdrawing-nt.org/docs/) · MIT license. Includes
[wgpu-native](https://github.com/gfx-rs/wgpu-native) (MIT or Apache 2.0).
