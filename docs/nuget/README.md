[![System.Drawing.Managed: same System.Drawing, every platform, faster. See how it works at systemdrawing-nt.org.](https://raw.githubusercontent.com/iceteagroup/System.Drawing.Managed/main/docs/images/banner/banner-dark.svg)](https://systemdrawing-nt.org)

[Doom](https://systemdrawing-nt.org/doom) · [Performance](https://systemdrawing-nt.org/performance) · [Examples](https://systemdrawing-nt.org/docs/examples/svg/) · [Docs](https://systemdrawing-nt.org/docs/)

# IceTeaGroup.SystemDrawing-NT

**The System.Drawing API, rewritten from scratch in managed .NET.** It runs everywhere .NET runs: Windows,
Linux, macOS, Android, iOS, containers, servers and the browser (WebAssembly). There's no GDI+, libgdiplus or native library.
Only the members that need something the platform does not have, such as Windows handles or screen capture, throw
PlatformNotSupportedException.

It is the foundation of [WinForms-NT](https://winforms-nt.org), [WPF-NT](https://wpf-nt.org) and
[MAUI-NT](https://maui-nt.org), and is used by
[Wisej.NET](https://wisej.com).

- **Clean room.** The engine was written from scratch and is checked against more than 1,300 real GDI+
  reference images.
- **Fast.** On a Windows PC it is faster than System.Drawing.Common (GDI+) in 89 of 91 tests, 3.8 times on average, and
  faster than SkiaSharp in 82 of 95. On an Apple M1 it is faster than SkiaSharp in 83 of 95. Measured on
  January 1, 2027, on the processor ([all results](https://github.com/iceteagroup/sdm-benchmarks)). It scales across
  threads instead of serializing on a global lock.
- **Server friendly.** Thread-safe across instances, with pooled buffers. Peak memory is on par with GDI+, and an
  idle process gives the memory back.
- **Drop-in.** The same types and namespaces: Bitmap, Graphics, Font, GraphicsPath, Region,
  ImageAttributes, PrintDocument and the rest. Targets .NET Framework 4.8 and .NET 8, 9 and 10; applications on
  later .NET versions use the .NET 10 build. In C# projects the
  package sets System.Drawing.Common aside automatically, in Visual Basic projects too except on Microsoft's Windows
  Forms, WPF and .NET Framework (see the README).

![System.Drawing.Managed performance compared with GDI+ and SkiaSharp](https://raw.githubusercontent.com/iceteagroup/system.drawing.managed/main/docs/nuget/images/benchmarks.png)

## SVG, built in

Image.FromFile("logo.svg") simply works. SVG and SVGZ render as vectors, sharp at any size, with CSS, gradients,
patterns, masks, filters and text. A single property recolours monochrome icons.

![SVG rendered by System.Drawing.Managed](https://raw.githubusercontent.com/iceteagroup/system.drawing.managed/main/docs/nuget/images/svg-gallery.png)

```csharp
var icon = new SvgImage("save.svg") { TintColor = Color.White };
g.DrawImage(icon, new Rectangle(0, 0, 64, 64));
```

## Every format

| Format | Load | Save |
|---|---|---|
| BMP, GIF (animated), JPEG, PNG (animated), TIFF (multi-page), WebP (animated) | ✓ | ✓ |
| AVIF (managed AV1 decoder), HEIC (operating system decoder) | ✓ | |
| JPEG XL (animated) | ✓ | |
| JPEG 2000, PSD and PSB (flattened picture) | ✓ | |
| Camera raw: CR2, NEF, ARW, DNG (embedded JPEG preview) | ✓ | |
| ICO | ✓ | via Icon.Save |
| WMF, EMF, EMF+ | ✓ played as vectors, enumerated | ✓ recorded |
| SVG, SVGZ | ✓ as vectors | ✓ |
| PDF (multi-page) | ✓ as vectors | ✓ vector or raster pages |

With useEmbeddedColorManagement (or the System.Drawing.Managed.UseEmbeddedColorManagement switch), embedded ICC
profiles (matrix and table, RGB and gray), AVIF/HEIC CICP colors and PNG gamma are converted to sRGB, in managed code.

## And more

- **Printing:** PrintDocument with Windows and CUPS printers, preview, and PDF output.
- **Browser-accurate text:** measures text exactly as Chrome or Firefox lays it out (TextLayoutMode.Css), with
  letter and word spacing, justification, hyphens, word-break, OpenType features, variable font axes and skip-ink
  underlines (CssTextOptions).
- **Color fonts and emoji:** COLR version 0 and 1 (gradients, transforms, blend modes), OpenType-SVG, CBDT and sbix,
  with palette selection.
- **Many fonts, little memory:** installed fonts are memory-mapped, loaded only when they draw, and indexed once per
  host (the index is cached on disk).
- **Effects:** fast Gaussian blur, drop shadows and opacity masks (ImageEffects).
- **MCP server for AI agents:** tools/mcp/systemdrawing-nt.dll in this package lets an agent load, draw, edit and
  save images in every format above. Run it with dotnet &lt;package folder&gt;/tools/mcp/systemdrawing-nt.dll --root &lt;folder&gt;
  (.NET 10 or later).

Website: [systemdrawing-nt.org](https://systemdrawing-nt.org) · Source: [GitHub](https://github.com/iceteagroup/system.drawing.managed)
· License: [MIT](https://github.com/iceteagroup/system.drawing.managed/blob/main/LICENSE.txt) (LICENSE.txt in the package)

Created by Gianluca Pivato (Ice Tea Group), developed together with Claude (Anthropic's AI model). Copyright (c) Ice Tea Group LLC, MIT license.
