<p align="center">
<a href="https://systemdrawing-nt.org"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/banner-dark.svg"><img src="docs/images/banner/banner-light.svg" alt="System.Drawing.Managed: same System.Drawing, every platform, faster. See how it works at systemdrawing-nt.org." width="100%"></picture></a>
<br>
<a href="https://systemdrawing-nt.org/doom"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/doom-dark.svg"><img src="docs/images/banner/doom-light.svg" alt="Doom" width="25%"></picture></a><a href="https://systemdrawing-nt.org/performance"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/performance-dark.svg"><img src="docs/images/banner/performance-light.svg" alt="Performance" width="25%"></picture></a><a href="https://systemdrawing-nt.org/docs/examples/svg/"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/examples-dark.svg"><img src="docs/images/banner/examples-light.svg" alt="Examples" width="25%"></picture></a><a href="https://systemdrawing-nt.org/docs/"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/banner/docs-dark.svg"><img src="docs/images/banner/docs-light.svg" alt="Docs" width="25%"></picture></a>
</p>

# System.Drawing.Managed

**Release date: January 12, 2027**

Fully managed replacement for System.Drawing.Common with its own imaging, drawing, text, SVG and metafile engine.

It is the foundation of [WinForms-NT](https://winforms-nt.org), [WPF-NT](https://wpf-nt.org) and
[MAUI-NT](https://maui-nt.org), and is used by
[Wisej.NET](https://wisej.com).

It runs on .NET and .NET Framework.

<p align="center">
<a href="https://systemdrawing-nt.org"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/images/infographic/infographic-dark.svg"><img src="docs/images/infographic/infographic-light.svg" alt="System.Drawing-NT, New Technology for drawing in .NET. The newest: GDI+ is from 2001, Skia from 2008, Direct2D from 2009, SkiaSharp from 2016, System.Drawing-NT from 2026. The most complete: photos, animations, Photoshop and camera raw files, vectors, PDF documents and metafiles. New ways to draw: fluent calls, an MCP server, an adaptive GPU package and expressions. The fastest overall in our CPU benchmarks: on average 3.8x GDI+ and 2.0x SkiaSharp on Windows, 1.8x SkiaSharp on a Mac; multithreaded, parallel, with bounded memory. Every platform: Windows, Linux, macOS, Android, iOS and the browser with WebAssembly. All managed code. Free and open source, MIT license." width="100%"></picture></a>
</p>

## Performance

Measured on January 1, 2027, with every library on the same computer. There are two separate comparisons: drawing on the
processor, and drawing on the graphics card with the optional [GPU package](Gpu/README.md).

**On the processor: 95 drawing, text, image and JPEG tests**

| Computer | Compared with | SDM is faster in | On average |
|---|---|--:|--:|
| Windows PC, Core i7-8700K | GDI+ | **89 of 91** | 3.8x |
| Windows PC, Core i7-8700K | SkiaSharp 4 | **82 of 95** | 2.0x |
| Mac mini, Apple M1 | SkiaSharp 4 | **83 of 95** | 1.8x |
| Linux x64, cloud VM, 4 CPUs | SkiaSharp 4 | **94 of 95** | 2.9x |
| Linux x64, cloud VM, 4 CPUs | SkiaSharp 3 | **83 of 95** | 1.6x |

SkiaSharp 4 is slower than SkiaSharp 3 on Linux x64, so both are listed. GDI+ has no version of 4 of the tests. The
average is the geometric mean.

Some of the tests on the Windows PC, in milliseconds:

| Test | SDM | GDI+ | SkiaSharp 4 |
|---|--:|--:|--:|
| Load, resize and save JPEG photos | **489** | 1618 | 1023 |
| Draw text | **0.34** | 1.73 | 0.56 |
| Fill 1,000 rectangles | **0.63** | 7.20 | 0.95 |
| Rotate an image | **9.7** | 43.8 | 23.6 |
| Render a vector map | **11.6** | 28.7 | 37.4 |
| Draw a 4K window | **8.5** | 29.3 | 11.0 |

**On the graphics card**, with `GpuMode.Full`, which an application has to switch on:

| Compared with | Windows PC, Radeon Pro WX 2100 | Mac mini, Apple M1 |
|---|--:|--:|
| SkiaSharp on the GPU, 15 animated demos at 1920 x 1080 | **15 of 15** | **14 of 15** |
| SkiaSharp on the GPU, drawing tests | **49 of 69** | **66 of 69** |
| ProGPU, drawing tests | **63 of 64** | **68 of 68** |

The numbers count the tests in which SDM is more than 5% faster and the picture stays on the graphics card. The tests draw
the same scene repeatedly, and SDM reuses shapes that are drawn again in the same place.

The [SDM-Benchmarks](https://github.com/iceteagroup/sdm-benchmarks) repository has the code, every result, and the reports for Linux ARM64,
Android, iOS and WebAssembly.

## Image formats

| Format | Load (`Image.FromFile`/`FromStream`, `new Bitmap(...)`) | Save |
|---|---|---|
| BMP, GIF, JPEG, PNG, TIFF | yes | yes |
| ICO | yes | no encoder yet (GDI+ has none either); `Icon.Save` writes ICO files |
| **Animated PNG** | yes, its frames as those of an animated GIF | yes |
| WebP | yes, with the frames of an animation | yes; a loaded animation keeps its frames |
| **JPEG 2000** (JP2, J2K) | yes | no encoder yet |
| **JPEG XL** (JXL) | yes, with the frames of an animation | no encoder yet |
| **PSD, PSB** (Photoshop) | yes, the flattened picture | no encoder yet |
| **Camera raw** (CR2, NEF, ARW, DNG) | the embedded JPEG preview, as a JPEG image | N/A |
| **AVIF** (AV1 in HEIF) | yes, decoded by SDM | no encoder yet |
| **HEIC** (HEVC in HEIF) | yes, decoded by the operating system's decoder | N/A |
| WMF, EMF, EMF+ (`Metafile`) | yes, played as vectors | as a raster format |
| **SVG, SVGZ** (`System.Drawing.Svg.SvgImage`) | yes, rendered as vectors | original bytes (`ImageFormat.Svg`) or a raster format |
| **PDF** (`System.Drawing.Pdf.PdfImage`) | yes, pages rendered as vectors (one frame per page) | original bytes; any image as PDF pages (`ImageFormat.Pdf`): metafiles and SVG as vectors, bitmaps as raster, multi-page with `SaveAdd` |

### AVIF and HEIC

AVIF and HEIC images load as `ImageFormat.Heif` (`Image.RawFormat`), recognized by content. Both are HEIF files: SDM
reads the container itself (the primary image, grids of cells, the alpha plane, ICC profile and Exif as property items)
and applies its display transforms in the order MIAF requires: clean aperture (crop), rotation (`irot`), mirroring
(`imir`). An image with alpha is `Format32bppArgb`, one without `Format24bppRgb`; 10- and 12-bit images are reduced to 8
bits per channel. Their colors are converted to sRGB with color management (below); without it a Display P3 image
keeps its values.

- **AVIF is decoded by SDM**, in managed code on every platform: a decoder of AV1 key frames written from the AV1
  specification (all of it but intra block copy: 8 to 12 bits, 4:0:0 to 4:4:4, palette, filter intra, CfL, quantizer
  matrices, the loop filter, CDEF, superres, loop restoration and film grain). It decodes the corpus of
  `tools/AvifCorpus` (files from libaom, rav1e and SVT-AV1) bit for bit as dav1d does, and its RGB is within 3 levels of
  libavif's and 2 of Chrome's (YUV to RGB rounding). A 2400 x 1600 photo takes about 0.7 s on one core. Chrome shows a
  clean aperture uncropped; SDM crops, as HEIF and MIAF say.
- **HEIC is decoded by the operating system**, as HEVC is covered by patent licensing: Windows Imaging Component with the
  HEIF Image Extensions and HEVC Video Extensions (Microsoft Store), ImageIO on macOS and iOS, `AImageDecoder` on
  Android 11 and later, libheif with an HEVC plugin (`libheif1`, `libheif-plugin-libde265`) on Linux and FreeBSD. Without
  one, loading throws an exception that says what to install. Tested with libheif; the Windows, Apple and Android paths
  are not tested by the repository's test suites.

### Animated PNG and WebP, JPEG 2000, JPEG XL, Photoshop and camera raw files

These go beyond GDI+ too. All are recognized by content and decoded in managed code on every platform, with 8 bits per
channel.

- **Animated PNG** works like an animated GIF: `GetFrameCount(FrameDimension.Time)`, `SelectActiveFrame`,
  `ImageAnimator`, the delays in `PropertyTagFrameDelay` (1/100 s) and the loop count in `PropertyTagLoopCount`. GDI+
  shows only the still image. `Save` as PNG keeps the animation of a loaded file. To make one, set the frame delay
  property on the first image, then call `Save` with `EncoderValue.MultiFrame`, `SaveAdd` per frame and `SaveAdd` with
  `EncoderValue.Flush`. The frames match Chrome's (`tools/ApngCorpus`). An invalid animation loads as its still image.
- **Animated WebP** plays like an animated GIF too, with the same frame dimension, delays (1/100 s) and loop count. `Save`
  as WebP keeps the frames of a loaded animation, and its delays to the millisecond unless the property is changed.
- **JPEG 2000** images load as `ImageFormat.Jpeg2000`, with the decoder that PDF files use. The pixels are those of
  OpenJPEG (`tools/Jp2Corpus`), within 1 level for the irreversible transform. High-throughput JPEG 2000 (JPH) is not supported.
- **JPEG XL** images load as `ImageFormat.JpegXl`, with a decoder ported from libjxl: lossy and lossless images, recompressed
  JPEG files, layers, transparency, spot colors and animations, whose frames work like those of an animated GIF. The
  decoder matches libjxl on the 41 pictures of the JPEG XL conformance suite. The orientation is applied. Lossy images
  with an ICC profile are converted to sRGB; the others keep their colors and profile. Compressed Exif metadata is read
  on .NET, not on .NET Framework.
- **Photoshop** files load as `ImageFormat.Psd`: the flattened picture, in every color mode and depth, with its
  transparency. Layers are not read. A file saved with "Maximize Compatibility" off has no flattened picture and does
  not load. CMYK files are converted to RGB without their profile, as CMYK JPEG files are.
- **Camera raw** files show the largest JPEG preview the camera stored, often the full size of the photo; the sensor data
  is not developed. The image is a JPEG image (`ImageFormat.Jpeg`) with the camera, orientation, date and exposure
  properties of the raw file. As with a JPEG file, the orientation is a property and is not applied. A raw file without
  a preview, such as some DNG files written by phone apps, does not load.

PDF and SVG go beyond GDI+, which has neither format. Both are recognized by content, in managed code on every target.

SVG goes beyond GDI+, which cannot load it (its `Image.FromFile` throws `OutOfMemoryException`, `ExternalException` from .NET 10 on): with SDM,
`Image.FromFile("drawing.svg")` returns an `SvgImage` that behaves like a metafile. The format is recognized by
content, never by file extension. See [docs/svg/README.md](docs/svg/README.md#svg-as-an-image).

### Color management

`Image.FromFile(path, useEmbeddedColorManagement: true)`, `Image.FromStream(stream, true)`, `new Bitmap(path, true)`
and `new Bitmap(stream, true)` convert the colors of the file to sRGB from its embedded description, as GDI+ does;
GDI+ ignores the flag in the other overloads, and so does SDM by default. The opt-in AppContext switch
`System.Drawing.Managed.UseEmbeddedColorManagement` converts every image loaded, by any of these methods (beyond GDI+).
The conversion is managed code on every platform (no LittleCMS or system color management module):

- **ICC profiles** embedded in PNG (`iCCP`), JPEG (APP2), TIFF, WebP (`ICCP`), AVIF and HEIC (`colr`), version 2 and 4:
  RGB profiles with a matrix and curves (gamma, parametric and table curves) or with an `A2B0` table (`lut8Type`,
  `lut16Type`, `lutAtoBType`; Lab or XYZ connection space), and gray profiles. Table profiles are converted with their
  perceptual table, as LittleCMS and Chrome do by default, with black point compensation as LittleCMS applies it.
- **CICP colors** of AVIF and HEIC files without a profile (ITU-T H.273): BT.709, Display P3, DCI-P3 and BT.2020
  primaries with the sRGB, BT.709, gamma and linear curves; high dynamic range (PQ, HLG) is mapped to the SDR
  reference white of ITU-R BT.2408 (PQ 203 cd/m², HLG 75%) and clipped.
- **PNG `gAMA` and `cHRM`** without `sRGB` or `iCCP` (gamma 2.2 with the sRGB primaries is taken as sRGB, as libpng
  does).

The results are within 1 level of LittleCMS 2.19 (perceptual intent to its sRGB profile, unoptimized): the corpus of
`tools/IccCorpus` (profiles built with LittleCMS) and the images embedding them. A converted image no longer has the
profile, gamma and chromaticity property items, so that saving it does not describe its sRGB pixels with them. CMYK and
Lab profiles are not converted (CMYK files are converted to RGB without the profile, as before), nor are profiles that
cannot be read, 48 and 64 bpp images, and HEIC images on Apple systems, whose decoder (ImageIO) converts the colors to
sRGB itself. A JPEG file is converted as it is decoded, on first use and at reduced size for `DrawImage` too. The cost
is about 35 ns per pixel for matrix profiles and 75 ns for table profiles on one core.

### Limits on untrusted images

The decoders check the sizes a file declares against limits before they allocate: one frame can have at most 2^28
pixels (a 16384 x 16384 image), and the decoded frames of one file at most 2 GiB; a file over either fails to load like
any invalid image. A server that decodes uploads can lower them with the AppContext values
`System.Drawing.Managed.MaxImagePixels` and `System.Drawing.Managed.MaxImageBytes` (numbers, read once at the first
load; a value that is not positive, or above the default, is ignored):

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.Drawing.Managed.MaxImagePixels" Value="67108864" />
  <RuntimeHostConfigurationOption Include="System.Drawing.Managed.MaxImageBytes" Value="536870912" />
</ItemGroup>
```

or in `runtimeconfig.json` (`"configProperties": { "System.Drawing.Managed.MaxImagePixels": 67108864 }`).

## SVG

`SvgImage` and `SvgDocument` render SVG and SVGZ as vectors (see [docs/svg/README.md](docs/svg/README.md)).

**Tint colour.** `SvgImage.TintColor` (and `SvgRenderOptions.TintColor` for `SvgDocument.Render`/`ToBitmap`) draws
a monochrome icon in any colour: when it is not `Color.Empty` (the default, the original colours), every paint takes
the red, green and blue of the tint and keeps its own alpha, multiplied as usual by fill-opacity, stroke-opacity,
opacity and group opacity. Fills, strokes, text, markers, gradient stops (each stop becomes the tint with the stop's
alpha), patterns, flood-color, lighting-color and `currentColor` (which then equals the tint) are tinted; embedded
raster `<image>` elements become the tint with the image's alpha (a silhouette). Mask content is not tinted (its
luminance defines the mask), and the alpha of the tint is ignored. The tint is applied where paints are resolved:
no extra layer or rendering pass, and antialiasing is unchanged.

```csharp
using SvgImage icon = new("save.svg", Color.SteelBlue);  // or new SvgImage(stream, tint), or icon.TintColor = ...
g.DrawImage(icon, new Rectangle(0, 0, 32, 32));          // every DrawImage overload, with or without ImageAttributes
icon.TintColor = Color.White;                            // the next draw, raster or save uses the new value
```

The tint can change at any time; DrawImage (with and without `ImageAttributes`), the raster (`new Bitmap(icon)`,
`TextureBrush`, a raster `Save`, metafile recording), `GetThumbnailImage` and `Clone` all use it, on every target
(the cached raster is rendered again on its next use after the tint changes).

**Stored in the SVG bytes.** When the tint is set, saving as `ImageFormat.Svg` (`Save(stream)`, `Save(file)`, the
`ImageConverter` byte array and serialization) writes the bytes as loaded followed by an XML processing instruction
after the root element:

```xml
<svg ...>...</svg>
<?sdm-tint #FF4682B4?>
```

The instruction is a line feed, then `<?sdm-tint #AARRGGBB?>` (eight uppercase hexadecimal digits of `Color.ToArgb`).
A processing instruction is allowed after the root element, so the file stays valid XML and other SVG viewers show the
original colours. An `sdm-tint` instruction that already ends the file is replaced, never duplicated; without a tint
the bytes are written without it, so an image loaded without one is saved byte for byte as it was loaded (the
"original" bytes are the file as loaded: an image loaded with an instruction and saved with another tint writes the
new instruction instead). SVGZ is decompressed, changed and compressed again (and kept as it is when nothing
changes); UTF-16 files get the instruction in UTF-16. Loading (`Image.FromFile`, `FromStream`, the `SvgImage` and
`Bitmap` constructors) reads the instruction and sets `TintColor`; the renderer ignores it. A value set in code after
loading wins: `new SvgImage(stream, tint)` with a tint other than `Color.Empty` overrides the stored one, and so does
setting `TintColor`. Serialization also stores a `TintColor` ARGB value next to the `Data` bytes, which takes
precedence when present, and an `SvgImage` deserializes as an `SvgImage`.

**Designer and resx.** `ImageConverter` shows a `TintColor` sub-property under an `SvgImage` property in the
property grid (Bitmap and Metafile properties are unchanged). Its `GetCreateInstanceSupported` is true for an
`SvgImage` value, so editing TintColor creates a new `SvgImage` (a copy with the new tint, through `CreateInstance`)
that the grid assigns to the property: the WinForms designer marks the form as changed and writes the resx again.
The resx stores the image as the converter's byte array, which carries the instruction, so the tint comes back
when the form loads; a `TintColor` assigned in code after `InitializeComponent` wins.

## Video

`System.Drawing.Video.VideoWriter` writes a video file from pictures, which GDI+ cannot do: each frame is an `Image`, or
is drawn with a `Graphics`. AVI files are written in managed code on every platform, with no codec to install; MP4 files
use the H.264 encoder of the computer (tested on Ubuntu 24.04, Windows 11 and macOS 27).

```csharp
using System.Drawing.Video;

using var video = new VideoWriter("chart.avi", 1280, 720, framesPerSecond: 30);
video.AddFrame(title, count: 60);                       // an Image, held for two seconds
for (int i = 0; i < 300; i++)
{
    video.AddFrame(g => DrawChart(g, progress: i / 299f));  // or draw the frame
}
```

- **MP4.** A name that ends in `.mp4` (or `VideoWriterOptions.Format`) gives an MP4 file with H.264 pictures, which browsers
  and phones play and which is much smaller. SDM contains no H.264 encoder and uses the one of the computer: Media
  Foundation on Windows (an N edition needs the Media Feature Pack), VideoToolbox on macOS, and on Linux OpenH264 2.x, if
  you install it (`libopenh264`). `VideoWriter.IsSupported(VideoFormat.Mp4)` tells whether there is one; without one the
  constructor throws a `PlatformNotSupportedException` and leaves an existing file as it was. The width and the height are
  even numbers, and the encoder sets the smallest and the largest size (Windows 11 refused 32 x 32 and took 48 x 48).
- **AVI.** An AVI file with Motion JPEG pictures: every frame is a JPEG picture, so a video can be cut at any frame.
  It is the long-established format of video editors and desktop players; browsers do not play it. The tests check
  the files with ffmpeg, which reads every frame and every sound sample back, also from a file over 3 GiB.
  `VideoWriterOptions.Quality` (1 to 100, default 85) sets the size and the quality of the pictures.
- **Frames.** A picture of another size is scaled to fit the video and centered, keeping its shape; what it leaves free,
  and what is behind transparent pixels, has `VideoWriterOptions.BackColor` (black). `AddFrame(image, count)` holds a
  picture: it is stored at the start and twice at the end of its time, and the frames between take 24 bytes each (in an MP4 file
  it is stored once a second and twice at its end).
- **Sound.** With `VideoWriterOptions.AudioSampleRate` set (and `AudioChannels`, 1 or 2), `AddAudio` takes 16-bit PCM
  samples. The writer stores them beside the frames of their time, whenever they are added. An MP4 file has AAC sound
  where the system can write it for the sample rate (Windows: 44100 and 48000; macOS: up to 48000), and otherwise
  lossless FLAC, always on Linux; browsers play FLAC in MP4, and some other players do not.
- **Speed.** The frames of an AVI file are compressed on the thread pool, as many at a time as the machine has cores, and
  written in the order they were added; those of an MP4 file by the encoder, beside your code. Memory stays at that many frames.
- **Long videos.** An AVI file over 1 GiB is written with the OpenDML extensions of the AVI format, up to 256 GiB. Its first
  gigabyte is also a complete file of the older kind, for a player that does not know the extensions.
- **Limits.** The frame rate goes up to 1000 and is stored as a fraction (29.97 as 30000/1001). A writer is used from
  one thread at a time, and writes to a file or to a stream that can seek. When the disk is full `AddFrame` throws an
  `IOException`; closing the writer then completes the file with the frames before it.

## Comparing images

`System.Drawing.Comparison.ImageComparer` tells which pixels of two images differ, where and how much: for tests of user
interfaces and renderers, on every platform.

```csharp
using System.Drawing.Comparison;

ImageComparisonResult result = ImageComparer.Compare(expected, actual, new() { Tolerance = 24, EdgeTolerance = 1 });
if (!result.IsMatch)
{
    using Bitmap picture = result.CreateDifferenceImage(expected);
    picture.Save("difference.png");
    Assert.Fail(result.ToString());   // 50 of 20000 pixels differ (0.25 %): 10 x 5 at (150, 60): 50 pixels, by up to 255.
}
```

- **What counts.** By default every difference. `Tolerance` (0 to 255) is what a color channel may differ. `IgnoredAreas`
  leaves out a clock or a caret. Pixels that only one of two images of different sizes has are different.
- **Moved by a pixel.** With `EdgeTolerance` 1 (up to 4), text and shapes that moved by a pixel or a part of one do not
  count: one move must explain a pixel and all pixels within two of it. Moves by a part of a pixel need a `Tolerance` of
  about 24. Measured on the letters and digits of Arial at 11, 13 and 16 pixels, each moved in 8 ways: 4 false alarms in
  1,488. Of the 1,891 pairs of different characters, 21, 6 and 1 passed as equal, 3, 1 and 0 of them two digits (such as
  6 and 8): use a smaller tolerance for small text that must be exact. Another hinting or weight of the font is not
  harmless, and a shape that only gets a pixel wider can be missed: compare with 0 for that.
- **Regions.** `Regions` lists the changed parts, the largest first: pixels at most `RegionDistance` (8) apart are one.
- **Difference image.** `CreateDifferenceImage` shows the different pixels in red and the harmless ones in amber over a
  faded copy of an image, with a blue frame around each region, so that a single pixel is easy to find.
- **Numbers.** `MaxDifference`, `MeanDifference` and `PeakSignalToNoiseRatio` of the result, and
  `ImageComparer.GetStructuralSimilarity`: the SSIM index of Wang et al. (2004), which the tests compare with another
  implementation.
- **Transparency.** Colors are compared as they are seen, on black and on white: a transparent pixel has no color.
- **Speed.** The work is spread over the cores, and equal rows are skipped. Two screens of 3840 x 2160 full of small text on
  4 cores: 2 ms when they are equal, 36 ms when all text moved by a pixel (45 ms with `EdgeTolerance` 1, 68 ms with 3), and
  58 ms for the structural similarity.

`ImageComparer.Find` finds a small picture in a larger one, such as a button in a screenshot:

```csharp
foreach (ImageMatch match in ImageComparer.Find(screenshot, button, new() { MinSimilarity = 0.9 }))
{
    Console.WriteLine(match);   // 160 x 55 at (505, 70): 1
}
```

- **Matches** come with the most similar first and do not overlap. `Similarity` is the SSIM index over the whole picture, of
  its worst color channel: 1 for an exact copy. Another color or contrast lowers it, as another shape does.
- **Any background.** Pixels of the picture that are not opaque match anything, so an icon is found wherever it is drawn.
- **Same size.** A picture that is scaled or turned is not found. Text drawn at another part of a pixel is less similar:
  use a `MinSimilarity` of about 0.8 for it.
- **Speed.** Every position is judged, without a reduced image that could miss small details. On 4 cores a picture of
  100 x 30 is found in 0.2 seconds on a 3840 x 2160 screen full of text, one of 400 x 300 in about 2 seconds.

AI agents use both through the `compare` and `find_image` tools of the [MCP server](tools/Mcp/README.md).

## QR codes and barcodes

`System.Drawing.Barcodes.Barcode` draws QR Codes, Data Matrix and linear barcodes on every platform, on a bitmap, a window, a
printer or a PDF page:

```csharp
using System.Drawing.Barcodes;

using Bitmap picture = Barcode.Create("https://systemdrawing-nt.org").ToBitmap(moduleSize: 8);

Barcode ean = Barcode.Create("950110153000", BarcodeFormat.Ean13);
Console.WriteLine(ean.Text);   // 9501101530003, with its check digit
ean.Draw(graphics, new RectangleF(20, 20, 240, 120));
```

| `BarcodeFormat` | Holds |
|---|---|
| `QrCode` | any text (up to 7,089 digits, 4,296 capital letters or 2,953 bytes) or bytes |
| `DataMatrix` | any text (up to 3,116 digits or 1,555 bytes) or bytes; a rectangle with `BarcodeOptions.PreferRectangle` |
| `Code128`, `Code39`, `Codabar`, `Interleaved2of5` | ASCII; capital letters and digits; digits and a few signs; digits |
| `Ean13`, `Ean8`, `UpcA`, `UpcE`, `Itf14` | article numbers. A missing check digit is added, a wrong one is refused |
| `Gs1QrCode`, `Gs1DataMatrix`, `Gs1Code128` | GS1 element strings, `(01)09501101530003(17)280101(10)AB-123`. Lengths, check digits and dates are checked |

- **Sharp.** On pixels, every module gets the same whole number of them, at any scale of the screen: no bar is blurred or
  wider than another. Metafiles and PDF pages get vectors.
- **Small.** The data are divided among the encodings of a format for the fewest bits, and a QR Code gets a higher error
  correction when that is free (`Barcode.ErrorCorrection`).
- **Style.** `BarcodeStyle` has the colors, the quiet zone, the text under the bars and its font, and round modules or dots
  for QR Code and Data Matrix.
- **Logo.** `BarcodeStyle.Logo` is drawn in the middle of a QR Code. SDM counts the codewords that it hides in each block,
  makes it as large as leaves a third of the error correction free, and refuses a `LogoSize` that is over that. Use
  `BarcodeErrorCorrection.High` with it.
- **Checked.** The modules of all 160 versions and levels of the QR Code and of all 24 square sizes of Data Matrix equal those
  of another encoder, and more than 1,600 random codes of all formats were read back with another reader.
- **Not there yet:** reading codes from pictures, PDF417, Aztec, Micro QR Code, Kanji mode (such text is stored as UTF-8) and
  the two- and five-digit supplements of EAN.

AI agents draw them with the `barcode` operation of the [MCP server](tools/Mcp/README.md).

## Icons

`System.Drawing.Icon` has the System.Drawing.Common API on every target:

- an icon keeps its ICO file: `Save` writes every image (PNG images stay PNG) and `new Icon(icon, size)` picks
  another size from it; the image for a requested size (32 x 32 by default) is chosen like the Windows icon loader:
  closest size, then the deepest colour, then the larger image;
- `Graphics.DrawIcon`, `DrawIconUnstretched`, `ToBitmap` (32 bpp ARGB, transparency kept), `IconConverter`;
- `Icon.ExtractIcon` and `ExtractAssociatedIcon` read icon resources of PE files (.exe, .dll) and ICO files with a
  managed reader on Linux and macOS (Windows uses the shell; `ExtractIcon` on net48 uses the managed reader);
- `Handle`, `Icon.FromHandle`, `Bitmap.GetHicon` and `Bitmap.FromHicon` exist only on Windows and throw
  `PlatformNotSupportedException` elsewhere;
- `SystemIcons` and `SystemIcons.GetStockIcon` return real icons: SDM's own artwork
  ([Resources/Icons](Resources/Icons/README.md)), not the Windows images.

## Windows handles

The members of System.Drawing.Common that take or return window, device context and GDI handles exist, so that
compiled applications bind. Those that work fully only on Windows are obsolete with the warning `SDM0002` (compile time
only: compiled applications bind as before), and the remarks of all of them start with "Compatibility member.":

- `Graphics.FromHwnd(IntPtr.Zero)` (and `FromHwndInternal`) is a graphics at the resolution of the screen for measuring
  text and converting units, on every platform; what is drawn on it is discarded.
- On Windows `Graphics.FromHwnd(hwnd)`, `FromHdc` and `FromHdcInternal` draw on a copy of the window's client area or the
  device context's visible area, at its resolution, which `Flush` and `Dispose` copy to it (GDI+ draws on it directly).
  Elsewhere `FromHdc` throws `PlatformNotSupportedException` and `FromHwnd` of a window gives the measuring graphics.
- `Font.ToLogFont`, `Font.FromLogFont` and `System.Drawing.Interop.LOGFONT` (public on .NET 8 and later) are managed and
  work everywhere: a negative `lfHeight` is the em height in device pixels, a positive one the cell height; the font
  made from a `LOGFONT` has the unit `World`.
- `Bitmap.GetHbitmap`, `Image.FromHbitmap`, `Font.ToHfont`, `Font.FromHfont`, `Region.GetHrgn`, `Region.FromHrgn`,
  `Region.ReleaseHrgn` and `Graphics.GetHalftonePalette` give real GDI handles on Windows. Elsewhere they give handles
  that SDM resolves again but native code cannot use; since `DeleteObject` never reaches SDM, only the most recent 256
  of them stay valid (`ReleaseHrgn` frees a region handle at once).
- `Font.FromHdc` and `Bitmap.FromResource` work only on Windows. `Brush.SetNativeBrush` keeps the handle without using
  it. `Brush`, `SolidBrush` and `Image` have the `protected virtual void Dispose(bool)` of System.Drawing.Common.

On Windows all of these, and `Graphics.GetHdc`, `BufferedGraphics.Render(IntPtr)`, `Graphics.CopyFromScreen`, the icon
handles (`Icon.Handle`, `Icon.FromHandle`, `Bitmap.GetHicon`, `Bitmap.FromHicon`) and `Icon.ExtractAssociatedIcon` and
`ExtractIcon`, call the Win32 GDI, USER and shell functions themselves: SDM never needs System.Drawing.Common to run.
Only the implicit casts to and from System.Drawing.Common's `Image`, `Font` and `Icon` use it, and only applications
that have it call them. The casts are in the Windows builds only (`net48` and `netX.0-windows`): the `netX.0` build
that Linux, macOS, Android, iOS and WebAssembly get has no reference to System.Drawing.Common at all, so nothing, not
even the runtime binder of `dynamic` or reflection over SDM's types, tries to load it there. `GetHbitmap` gives a 32 bits-per-pixel DIB section with premultiplied alpha, blended over the
background color (`Color.FromArgb(0)` keeps the transparency), as GDI+ does; `GetHdc` of a bitmap gives the device
context of a DIB section with its pixels, and what GDI draws on it comes back opaque, the other pixels keep their alpha.

## APIs for WinForms

The System.Drawing.Common APIs WinForms needs, on every target (the .NET 9 ones too):

- `Graphics.FillRoundedRectangle`, `DrawRoundedRectangle` and `GraphicsPath.AddRoundedRectangle` (the `Size` is the
  size of the corner ellipse);
- `ImageAttributes.SetRemapTable`/`SetBrushRemapTable` with `ReadOnlySpan<ColorMap>` or
  `ReadOnlySpan<(Color OldColor, Color NewColor)>`, `new ColorMatrix(ReadOnlySpan<float>)` (25 values, row by row);
- `Graphics.DrawImageAbort` and the `DrawImage` overloads that take it: the callback is called once before drawing,
  and `true` draws nothing;
- `Graphics.GetNearestColor` (the color itself: a `Graphics` never draws on an indexed image);
- `System.Drawing.IDeviceContext`, implemented by `Graphics`: `GetHdc` works on Windows (the bitmap is copied into a
  DIB section and back on `ReleaseHdc`) and throws `PlatformNotSupportedException` elsewhere;
- `BufferedGraphics`, `BufferedGraphicsContext` and `BufferedGraphicsManager`: an offscreen 32 bpp premultiplied
  bitmap reused by its context (cleared each time), rendered with `SourceCopy` like GDI's `BitBlt`; the device
  context overloads are Windows-only.

## Screen capture

`Graphics.CopyFromScreen` (all four overloads) copies a block of the desktop into the target bitmap at the destination,
in device pixels (the world transformation, page unit and clip do not apply; the part outside the bitmap is dropped,
and an empty block copies nothing). It works on every platform:

| Platform | How | Source coordinates | `CopyPixelOperation` |
|---|---|---|---|
| Windows | GDI `BitBlt` from the screen's device context to `GetHdc` (SDM calls GDI itself) | pixels of the virtual screen; monitors left of or above the primary one are negative | all |
| Linux, FreeBSD (X11) | `XGetImage` of the root window, libX11.so.6 loaded at run time | physical pixels of the root window, which spans all monitors from (0, 0); never negative | `SourceCopy` |
| Linux, FreeBSD (Wayland) | the Screenshot portal of xdg-desktop-portal (`org.freedesktop.portal.Screenshot`) over D-Bus, through GLib's GIO (libgio-2.0.so.0) loaded at run time | pixels of the portal's screenshot of the whole desktop, from its upper-left corner; never negative | `SourceCopy` |
| macOS 14 and later | ScreenCaptureKit (`SCScreenshotManager`) | points of the global display space (`CGDisplayBounds`): (0, 0) is the upper-left corner of the main display, other displays may be negative | `SourceCopy` |
| macOS 12, 13 | `CGWindowListCreateImage` | as above | `SourceCopy` |
| Android, iOS, browsers | none: `PlatformNotSupportedException` | | |

- **Retina.** On macOS one point becomes one pixel: a display with a backing scale factor of 2 is captured at its
  physical resolution (2 x 2 pixels per point) and filtered down, so a 100 x 100 block is 100 x 100 points of the
  screen (200 x 200 physical pixels) and fills 100 x 100 pixels of the bitmap, on any mix of displays. The colors are
  converted to sRGB. X11 has no logical scaling: its coordinates are physical pixels.
- **Permissions.** macOS needs the Screen Recording permission (System Settings > Privacy & Security > Screen & System
  Audio Recording) for the application, or for the terminal or IDE that started it. Without it the first call shows
  the system prompt and every call throws `UnauthorizedAccessException` until the permission is granted and the
  application restarted. On Wayland the desktop may ask the user once (GNOME remembers the answer); a denied request
  throws `UnauthorizedAccessException`.
- **Wayland.** A session is Wayland when `WAYLAND_DISPLAY` is set or `XDG_SESSION_TYPE=wayland`; XWayland's `DISPLAY`
  is not used, as it shows only the X11 windows. Wayland gives no client the pixels of the desktop: the portal asks the
  compositor (GNOME, KDE, wlroots desktops such as Sway) for a screenshot of the whole desktop, which SDM reads, crops and
  deletes. Each call is a full screenshot: about 65 ms on a headless Sway, more on large desktops. Tested against the
  real xdg-desktop-portal on Sway and against a mock portal on a private bus (`WaylandPortalTests`).
- **Android, iOS, browsers.** These systems give applications no access to the screen (Android only through
  `MediaProjection` with a consent dialog, iOS and browsers only for the application's own content):
  `CopyFromScreen` throws `PlatformNotSupportedException`.
- **Host coordinates.** The source is in the platform's screen coordinates (the table). A host whose coordinates
  differ, such as a UI framework working in logical units (96-DPI pixels) on a scaled screen, sets
  `ScreenCoordinateConverter.Current` once at startup. SDM then maps the source rectangle with `ToPlatform`, captures
  that rectangle of the screen and resamples it to `blockRegionSize` (nearest neighbour at pixel centers: each pixel is
  the exact color of one screen pixel, never a blend). The destination and `blockRegionSize` stay in pixels of the
  bitmap. So `g.CopyFromScreen(Control.MousePosition, Point.Empty, size)` reads the pixels under the cursor at 150 %
  too. A mapping that keeps the size only moves the source (on Windows with every `CopyPixelOperation`); one that
  scales accepts only `SourceCopy` and a `Bitmap` target, on Windows too. `CopyFromScreen` is the only SDM API with
  screen coordinates today; any added later converts through the same converter. The methods are called from any
  thread, also concurrently.

  ```csharp
  sealed class LogicalScreen : ScreenCoordinateConverter
  {
      // The scale of the monitor under a point (1.5 at 150 %), from the host's monitor list.
      static double ScaleAt(Point p) => Host.MonitorAt(p).Scale;

      public override Point ToPlatform(Point host)
      {
          double scale = ScaleAt(host);
          return new Point((int)Math.Round(host.X * scale), (int)Math.Round(host.Y * scale));
      }

      public override Point ToHost(Point platform)
      {
          double scale = Host.MonitorAtPhysical(platform).Scale;
          return new Point((int)Math.Round(platform.X / scale), (int)Math.Round(platform.Y / scale));
      }
  }

  ScreenCoordinateConverter.Current = new LogicalScreen();
  ```

  The default `ToPlatform(Rectangle)` maps the two corners; a host with monitors of different scales overrides it
  when a rectangle can span them.
- **Unavailable capture** throws `PlatformNotSupportedException` with the reason: no `DISPLAY` and no Wayland session
  (console, SSH, services, containers); an X server that refuses the connection or a missing libX11; a Wayland session
  without xdg-desktop-portal, its Screenshot portal, the D-Bus session bus or GIO; a macOS process without access to
  the window server; a platform without capture.
- **Outside Windows** (and with a converter that scales) only `SourceCopy` is supported: the other operations combine the screen
  with the destination or with the brush of a GDI device context and throw `NotSupportedException` (before the session
  is looked at), as does a `Graphics` that does not draw on a `Bitmap`. Values that are not `CopyPixelOperation`
  members throw `InvalidEnumArgumentException` everywhere, as with System.Drawing.Common. The copied pixels are opaque
  and converted to the pixel format of the bitmap; the cursor is not captured; what no monitor covers is black (as
  `BitBlt` gives for the parts of the virtual screen between monitors of different sizes).

## Using SDM in WinForms and WPF applications

Windows Forms and WPF applications get System.Drawing.Common from the Windows Desktop framework, other projects from
the System.Drawing.Common package, and .NET Framework projects have `System.Drawing.dll`: they define the same
`System.Drawing` classes as SDM (`Bitmap`, `Graphics`, `Font`, `Pen`, ...). The package's MSBuild targets
(`buildTransitive/IceTeaGroup.SystemDrawing-NT.targets`) give those references the extern alias `sdc` before compilation, so
plain `System.Drawing.*` names bind to SDM in every C# project that references the package, directly or
transitively, with no alias on SDM:

- **.NET**: `System.Drawing.Common.dll` (framework or package) and the `System.Drawing.dll` facade get `sdc`. The
  structs (`Point`, `Size`, `Rectangle`, their `F` forms, `Color`, `KnownColor`, `SystemColors`) live in
  `System.Drawing.Primitives`, are the types SDM uses and stay global.
- **.NET Framework**: `System.Drawing.dll` gets `sdc`. It also defines the structs, so the package adds global using
  aliases for them (and for the converters and `System.Drawing.Design` types SDM does not define): plain `Point`,
  `Color`, `UITypeEditor`, ... work, fully qualified `System.Drawing.Point` does not (write `Point` or
  `sdc::System.Drawing.Point`). This needs C# 10 or later (`LangVersion`); with the net48 default, C# 7.3, the targets
  leave `System.Drawing.dll` global and say so in the build log. The aliases win over types of the same name in
  imported namespaces (WPF's `System.Windows.Point`, `Size`, `Rect`, `System.Windows.Media.Color`):
  `<SystemDrawingManagedGlobalUsings>false</SystemDrawingManagedGlobalUsings>` leaves them out.
- Aliases set by the project are kept: a reference with `Aliases="..."` (including `Aliases="global"`) on its
  `PackageReference` or `Reference` is left as it is. Visual Basic has no extern aliases: see "Visual Basic" below.

The System.Drawing.Common types stay reachable through the alias:

```csharp
extern alias sdc;

using System.Drawing;

Bitmap bitmap = new(32, 32);                       // SDM
sdc::System.Drawing.Image gdi = bitmap;            // System.Drawing.Common, through the implicit cast
pictureBox1.Image = bitmap;                        // the same cast, into a WinForms property
```

The package does not bring System.Drawing.Common (its reference is private), and SDM does not need it: only the
implicit casts above use it, in applications that have it (Windows Forms and WPF get it from the framework). The casts
are in the `net48` and `netX.0-windows` libraries of the package: a project that converts must target Windows
(`net10.0-windows`, as Windows Forms and WPF do). The
handle members (see [Windows handles](#windows-handles)) call Win32 themselves. `ToolboxBitmapAttribute` derives from
the framework's attribute only on .NET Framework, where `System.Drawing.dll` is always present.

### What stays System.Drawing.Common

Windows Forms' own API is typed with System.Drawing.Common. The implicit casts cover `Image` (and so `Bitmap`), `Font`
and `Icon` in both directions: `Control.BackgroundImage`, `PictureBox.Image`, `ButtonBase.Image`, `ImageList.Images.Add`,
`Control.Font`, `Form.Icon` take SDM objects as they are. The rest does not convert:

- `PaintEventArgs.Graphics` (and the `Graphics` of `DrawItem`, `DrawNode`, ... events) is System.Drawing.Common's:
  `Graphics g = e.Graphics;` no longer compiles (use `var`, or `sdc::System.Drawing.Graphics`), and SDM's `Pens`,
  `Brushes`, `SolidBrush` and enums (`SmoothingMode`, ...) do not fit its methods; its `DrawImage` takes an SDM image
  through the cast. Draw with `sdc::` objects there, or into an SDM `Bitmap` and draw that.
- Enums duplicated by SDM are distinct types: `Label.TextAlign = ContentAlignment.MiddleCenter` does not compile
  (`sdc::System.Drawing.ContentAlignment`), and neither does `PrintPreviewDialog.Document = new PrintDocument()` (SDM's
  `PrintDocument`).
- Each cast copies: SDM to System.Drawing.Common encodes the image (PNG, or its own format when GDI+ has an encoder)
  once and keeps the GDI+ image with the SDM one, which owns and disposes it; System.Drawing.Common to SDM encodes and
  decodes again into a new SDM `Image`, which then owns the GDI+ image: `(Bitmap)pictureBox1.Image` compiles but is
  not a `Bitmap`, and disposing the result disposes the control's image.
- WPF uses neither: pass images through an encoded stream (`Bitmap.Save` to a `MemoryStream`, `BitmapImage`).

### Keeping System.Drawing.Common as the default

A project that wants the behaviour from before the package targets sets the opt-out and reaches SDM through its own
alias:

```xml
<PropertyGroup>
  <SystemDrawingManagedReplacesSystemDrawing>false</SystemDrawingManagedReplacesSystemDrawing>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="IceTeaGroup.SystemDrawing-NT" Version="..." Aliases="sdm" />
</ItemGroup>
```

```csharp
extern alias sdm;

using System.Drawing;                               // System.Drawing.Common

using sdm::System.Drawing.Bitmap managed = new(16, 16);
pictureBox1.Image = managed;                       // the implicit cast
```

`Aliases="sdm"` (any aliases without `global`) on SDM alone also makes the targets leave System.Drawing.Common global.
To keep one System.Drawing.Common package reference global while the targets stay on, set `Aliases="global"` on it
and `Aliases="sdm"` on SDM; `Aliases="global"` on System.Drawing.Common next to a global SDM is ambiguous (CS0433).
Without the opt-out and without aliases, both are global and every shared name is ambiguous.

A framework's own workaround for the ambiguity (an `sdm` alias on the package, or a target that removes
System.Drawing.Common's compile references) is no longer needed; such a target still works next to the package targets,
which then find nothing left to alias. `tests/System.Drawing.Package.Tests/build.sh` packs the package and builds
these scenarios against it.

### Visual Basic

Visual Basic has no extern aliases: two references that define `System.Drawing.Bitmap` cannot be told apart in VB
(error BC30560, "'Bitmap' is ambiguous in the namespace 'System.Drawing'"). Instead, in VB projects on .NET the package
targets remove System.Drawing.Common and the `System.Drawing.dll` facade from the compile references, when nothing the
project compiles against needs them (their runtime assemblies stay, for SDM's conversions):

| VB project | With SDM |
|---|---|
| .NET 8 or later: console, service, ASP.NET, class library | Works: `System.Drawing` is SDM, also when System.Drawing.Common is referenced (directly or through another package). |
| [WinForms-NT](https://winforms-nt.org) (its SDK or a package reference) | Works: its API (`PaintEventArgs.Graphics`, `Control.Font`) is typed with SDM. |
| Windows Forms or WPF on the Windows Desktop framework | Ambiguous: their API is typed with System.Drawing.Common, which must stay. The build says so. |
| .NET Framework (`System.Drawing.dll` is always referenced, and holds the structs) | Ambiguous. |

In those projects the VB code cannot use System.Drawing.Common's types (which it could not name anyway);
`SystemDrawingManagedReplacesSystemDrawing=false` keeps the references, as for C#.

For Microsoft's Windows Forms or WPF, put the code that draws with SDM in a C# class library that references the
package with `PrivateAssets="all"` (so SDM is not a compile reference of the VB project) and exposes its results as its
own types or as `Stream`, `byte[]` or System.Drawing.Common images (through the implicit casts). Or move the
application to WinForms-NT, where VB uses SDM directly.

## Blur, drop shadows and opacity masks

System.Drawing has no blur, so user interfaces drawn with it (shadows under popups, acrylic backdrops, fading groups)
used to write their own. `System.Drawing.Imaging.ImageEffects` does it on every target, net48 included:

```csharp
// A drop shadow (CSS box-shadow / drop-shadow()): draw it, then the shape.
ImageEffects.DropShadow(g, panelPath, Color.FromArgb(128, 0, 0, 0), blurRadius: 12, offset: new PointF(0, 10));
g.FillPath(Brushes.White, panelPath);

// A blurred backdrop: blur a copy of what is behind the panel, then draw it clipped to the panel.
ImageEffects.GaussianBlur(backdrop, new Rectangle(0, 0, backdrop.Width, backdrop.Height), 14, BlurEdgeMode.Duplicate);

// An opacity mask (WPF OpacityMask, CSS mask) on a layer: a gradient fades the group out.
ImageEffects.ApplyOpacityMask(layer, new Rectangle(0, 0, layer.Width, layer.Height), fadeBrush);

// A toolbar of glass over what is drawn so far, with symbols that stay readable.
RectangleF bar = new(16, 16, 320, 44);
dark = GlassStyle.IsDarkOver(ImageEffects.MeasureBrightness(g, bar) ?? 1, dark);  // dark: a field, as it was before
ImageEffects.DrawGlass(g, bar, cornerRadius: 22, dark ? GlassStyle.Dark : GlassStyle.Light);
DrawSymbols(g, bar, dark ? Color.White : Color.Black);

// A plate of brushed brass.
MetalStyle brass = new() { Color = Color.FromArgb(217, 178, 90) };
ImageEffects.DrawMetal(g, new RectangleF(16, 80, 320, 120), cornerRadius: 16, brass);
DrawTitle(g, brass.IsDark ? Color.White : Color.Black);

// Walnut, and the same for carbon fiber, leather, paper, stone, plastic, a soft and a holographic surface.
ImageEffects.DrawWood(g, new RectangleF(16, 220, 320, 120), cornerRadius: 16, new WoodStyle { Color = Color.FromArgb(104, 66, 42) });
```

| Member | What it does |
|---|---|
| `GaussianBlur(Bitmap bitmap, Rectangle area, float radius)` | Blurs the pixels of `area` in place, reading transparent black outside it (the CSS `blur()` of an element). |
| `GaussianBlur(Bitmap, Rectangle, float, BlurEdgeMode edgeMode)` | Same; `BlurEdgeMode.Duplicate` repeats the edge pixels of the area instead (no faded edges, for backdrops). |
| `DropShadow(Graphics graphics, GraphicsPath shape, Color color, float blurRadius, PointF offset)` | Draws the blurred shadow of the shape, moved by `offset`, with the clip and compositing settings of the graphics. |
| `ApplyOpacityMask(Bitmap bitmap, Rectangle area, Brush mask)` | Multiplies the pixels of `area` by the alpha of `mask` painted over it. |
| `DrawGlass(Graphics graphics, RectangleF bounds, float cornerRadius, GlassStyle style)` | Lays a piece of glass over the picture: it blurs what is behind it, bends it at the rounded edge, and has a tint, a lit rim and a shadow. `GlassStyle` has `Light`, `Dark`, `FrostedLight`, `FrostedDark`, `AcrylicLight` and `AcrylicDark`. |
| `DrawMetal`, `DrawWood`, `DrawCarbonFiber`, `DrawLeather`, `DrawPaper`, `DrawStone`, `DrawPlastic`, `DrawSoft`, `DrawHolographic` `(Graphics graphics, RectangleF bounds, float cornerRadius, style = null)` | Draws a rounded plate of the material, with light on it and a shadow. The styles (`MetalStyle`, `WoodStyle`, ...) have a `Color`, `Highlight` and shadow, and tell with `IsDark` whether white text is easier to read on it; `MetalStyle.Polished`, `LeatherStyle.Stitched`, `StoneStyle.Pattern`, `PlasticStyle.Matte` and `SoftStyle.Pressed` vary it. |
| `DrawSurface(Graphics graphics, RectangleF bounds, float cornerRadius, SurfaceStyle style)` | Draws the plate of whichever of these styles it gets. |
| `MeasureBrightness(Graphics graphics, RectangleF bounds)` | How bright the picture is in the area, from 0 to 1, or `null` where there is none to read. |

- **Radius**: the standard deviation in pixels, as the CSS `blur()` radius and the SVG `stdDeviation`; up to
  `ImageEffects.MaxBlurRadius` (2000). From 2 on, the blur is the three box blurs of the CSS/SVG specification
  (size `floor(radius × 3 × sqrt(2π) / 4 + 0.5)`), below 2 a sampled Gaussian kernel; the cost does not depend on the
  radius.
- **Pixels**: premultiplied ARGB in integer arithmetic, so no colour bleeds from transparent pixels and the result stays
  valid. A `Format32bppPArgb` bitmap (the format of drawing layers) is blurred in its own memory, other formats are
  converted as `LockBits` converts them (a format without alpha keeps the colour of faded edges: use `Duplicate`).
- **Shadows**: only the alpha of the shape is blurred (about a quarter of the work of a colour blur). The world
  transformation applies to the shape and the offset, and scales the blur radius by the square root of its
  determinant. Only the part that can reach the visible clip area is computed.
- **Speed**: vector instructions where the runtime has them (AVX-512, AVX2, SSE or ARM64 NEON on CoreCLR; Mono's basic
  level; `System.Numerics.Vector` on .NET Framework), and several threads for large areas (the AppContext switch
  `System.Drawing.Managed.DisableParallelRendering` turns them off). The result is the same on every path and with any
  number of threads. The SVG `feGaussianBlur` runs on the same passes.
- **Glass**: `GlassStyle.Light` and `GlassStyle.Dark` are starting points; `BlurRadius`, `EdgeWidth`, `Refraction`,
  `Saturation`, `Tint`, `Highlight` and the shadow can be set. Glass reads the bitmap as it is, up to `GlassStyle.Margin`
  around it, so when something behind it changes, draw that whole area again and then the glass. On a metafile or a PDF
  page, and under a rotated or skewed transformation, only the shadow and the tint are drawn. When you choose the
  colour of symbols by the brightness behind them, use two limits, such as 0.36 and 0.48, so that they do not flicker.

On .NET 9 and later the effects of System.Drawing.Common work too: `Bitmap.ApplyEffect` and
`Graphics.DrawImage(Image, Effect, ...)` with the classes of `System.Drawing.Imaging.Effects` (blur, sharpen, tint, levels,
color balance, brightness and contrast, color matrix and its gray scale, sepia, invert and vivid presets, lookup tables
and the color curves). GDI+ computes them natively; SDM computes them itself from their documented behaviour, so the
pixels can differ from GDI+'s.

Composited layers are fast too: `DrawImage` of an unscaled image at whole pixels with an `ImageAttributes` colour matrix
(the usual opacity layer: an offscreen bitmap drawn with `Matrix33` = opacity) converts, adjusts and blends each row
directly, without copying and resampling the image, and an opacity-only matrix has its own vector kernel.

## Printing

`System.Drawing.Printing` has the System.Drawing.Common 8 to 11 API on every target: `PrintDocument`, `PrinterSettings`,
`PageSettings`, `PaperSize`, `PaperSource`, `PrinterResolution`, `Margins`, `MarginsConverter`, `PrinterUnitConvert`, the
event arguments, the controllers and the enumerations. It works in two layers:

- **Everywhere, without a printer**: the data classes (documented defaults, validation, `Clone`, `ToString`; one standard
  `PaperSize` per `PaperKind` in hundredths of an inch), exact unit conversions, and `PrintDocument.Print()` with
  `PreviewPrintController` and the SDM `PdfPrintController`. A page graphics is in hundredths of an inch
  (`PageUnit` is `Display`, as on a GDI+ printer); `PageBounds` and `MarginBounds` come from the page settings of each
  page, which `QueryPageSettings` can change.
- **With a printing backend**: the installed printers, the default printer, `IsValid`, the paper sizes, sources and
  resolutions of a printer, hard margins, DEVMODE handles, and printing with `StandardPrintController`. The backend of
  the platform is the default:
  - **Windows** (net8.0 to net10.0): the print spooler through winspool and GDI (P/Invoke, no System.Drawing.Common
    dependency). Each page is recorded by SDM against the printer and sent as vectors: its GDI records (an EMF, see
    [Metafile recording](#metafile-recording-emf-and-emf)) are played into the printer's device context with
    `PlayEnhMetaFile`. An image with an alpha channel (a PNG logo) drawn where nothing was drawn before is sent as
    its pixels over white, which is exact on white paper. A page with other transparency (translucent colours, an
    alpha image over other drawing, path gradients, image attributes, nested metafiles) is rasterized instead, at the printer resolution (at most `MaxRasterDpi`,
    below), in bands sent with `StretchDIBits`. The AppContext switch `System.Drawing.Managed.Printing.VectorPages` set
    to `false` rasterizes every page. `PrintToFile` passes `PrintFileName` to `StartDoc`. With "Microsoft Print to PDF"
    a two-page text document is a 5.5 KB PDF (raster pages: 375 KB), and its pages render like System.Drawing.Common's
    (0.04% of the pixels differ at 100 dpi, `tests/System.Drawing.Printing.Windows`).
  - **Linux and macOS**: CUPS, when libcups can be loaded (`libcups.so.2`, `libcups.2.dylib`). A job is one PDF drawn
    by SDM at the job resolution (at most `MaxRasterDpi`) and streamed to the queue with its options (copies,
    collation, sides, media, color mode, input slot, resolution); `PrintToFile` writes that PDF to `PrintFileName`.
  - **Android, iOS, or Linux without libcups**: none. The machine has no printers: `InstalledPrinters` is empty,
    `PrinterName` is "Default printer is not set." (as System.Drawing.Common), `IsValid` is false, `PaperSizes` are the
    standard sizes, page settings default to Letter with 1-inch margins, and `Print()` with `StandardPrintController`
    (the default controller) throws `InvalidPrinterException`.

#### Raster pages in bounded memory: `MaxRasterDpi`

A page that the native backends rasterize is drawn once (the `PrintPage` handler runs once per page) into an EMF+
recording, then played into bands of at most 16 MB, one after the other, each sent (Windows) or compressed into the
PDF (CUPS, `PdfPrintController`) before the next one is drawn. The bands put together are exactly the page drawn on one
bitmap. A Letter page at 600 dpi (5100 x 6600 pixels) needs one 16 MB band (plus a 12 MB 24-bit copy on Windows)
instead of a 135 MB bitmap.

`PrintingBackend.MaxRasterDpi` (default 600, from 72 to 2400) is the highest resolution of those pages; a printer of a
higher resolution receives the page at this resolution and scales it. Its initial value can be set in the project
file:

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.Drawing.Managed.Printing.MaxRasterDpi" Value="300" />
</ItemGroup>
```

or in `runtimeconfig.json` (`"configProperties": { "System.Drawing.Managed.Printing.MaxRasterDpi": 300 }`).

#### Servers: the `NativeBackend` switch

`document.Print()` with the default controller prints to the printers **of the machine that runs the code**. In a web
server (Wisej) that is the server, not the user's browser. To make sure nothing prints to the server's printers by
accident, turn the native backend off with the AppContext switch `System.Drawing.Managed.Printing.NativeBackend`
(default `true`, like WinForms), in the project file:

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.Drawing.Managed.Printing.NativeBackend" Value="false" />
</ItemGroup>
```

or in `runtimeconfig.json` (`"configProperties": { "System.Drawing.Managed.Printing.NativeBackend": false }`), or with
`AppContext.SetSwitch` before the first use of printing. The machine then has no printers until a backend is
registered; previews, PDF output and `DefaultPrintControllerFactory` keep working. `PrintingBackend.CreateNative()`
still creates the native backend, for a server that prints to its own printers on purpose (for example from a
registered backend that delegates to it for some sessions). This is the recommended setting for servers.

#### Behaviour measured on Windows

The printing classes follow System.Drawing.Common 8.0 on Windows, measured with a probe that runs the same code on both
libraries (`tests/System.Drawing.Printing.Windows`, run on `windows-latest` with "Microsoft Print to PDF"):

- `BeginPrint` comes **before** `OnStartPrint`; a cancel in `BeginPrint` raises `EndPrint` only; an exception in
  `BeginPrint` or `OnStartPrint` ends nothing.
- One `QueryPageSettingsEventArgs` serves the whole print (its `PrintAction` is `PrintToFile`, the default), with one
  copy of `DefaultPageSettings`: a change made for a page stays for the next pages.
- A page that cancels, or a handler that throws, ends the print: `EndPrint` sees `Cancel` false, `OnEndPrint` sees it
  true. A `PrintPage` handler that throws skips `OnEndPage`.
- `IsDefaultPrinter` is also true when `PrinterName` is set to the default printer's name (case-sensitive).
- `PrinterSettings.DefaultPageSettings` returns the same instance on every call.
- A `PrinterName` that does not exist: the page sizes, sources, bounds and printable area throw
  `InvalidPrinterException`, `PaperSizes` is empty, `Duplex` is `Simplex`, and every print (also a preview or a PDF)
  throws after `BeginPrint` and `OnStartPrint`. System.Drawing.Common also throws with no printer at all; SDM uses the
  defaults above instead, so previews and PDF output work on a machine without printers.
- The printable area (`PrintableArea`, `HardMarginX/Y`) is measured in portrait whatever `Landscape`.

A `PreviewPrintController` page is recorded against the printer when the printer is valid, as System.Drawing.Common
does: the page graphics has the printer resolution (`DpiX` 600) and the page image is 5099 x 6610 pixels at 599.72 x
600.86 dpi for Letter with "Microsoft Print to PDF", as with System.Drawing.Common. Without a valid printer (a server
with the native backend off, Linux without CUPS) SDM records against a 96 dpi display (816 x 1056 pixels for Letter),
where System.Drawing.Common throws. `GetHdc` of a preview page graphics works on Windows: what GDI draws on it
(TextRenderer, GDI calls) is recorded into the page as an EMF image; its device units are those of the display
(System.Drawing.Common: those of the printer). Known differences: the graphics of a preview page clips to the page
(System.Drawing.Common has no clip and a visible clip of the page). A controller whose `OnStartPage` returns `null`
gives `PrintPage` a null `Graphics` in SDM; System.Drawing.Common throws `NullReferenceException` after the page.

The printing classes are SDM's own on every target, net48 included (winspool on Windows).

`PreviewPrintController` records each page as an EMF+ `Metafile` (vectors and text, drawable at any size, like GDI+);
the image is the page at the printer resolution, or at 96 dpi (816 x 1056 pixels for Letter) without a valid printer,
and `UseAntiAlias` turns on anti-aliased shapes and text. Unlike GDI+, it needs no printer. `PreviewDpi` (an SDM
extension, from 24 to 2400, `null` by default) sets the resolution of the page graphics and images: with a valid printer
the page keeps the geometry of the printer's device at that resolution, without one the image is the page in whole
pixels (2550 x 3300 for Letter at 300 dpi). A server that sends previews to a browser chooses the size of the page images
with it (96 dpi without a printer by default; a registered backend with a valid printer gives its resolution).

`PdfPrintController` writes the printed pages to a PDF 1.4 file or stream, one PDF page per printed page, at the page
size of its page settings. Pages are rasterized at `Dpi` (300 by default) and stored losslessly (Deflate) or as JPEG
(`ImageCompression`, `JpegQuality`); a page with `PageSettings.Color = false` is stored in gray. The output does not
depend on the time, so the same document gives the same bytes. Lossless pages at a whole `Dpi` are rasterized in bands
of 16 MB (the peak memory of a page is a band plus its compressed image, whatever `Dpi`); JPEG pages, a fractional
`Dpi` and a subclass that overrides `OnPageCompleted` (which receives the page bitmap) draw each page on one bitmap:
4 bytes per pixel, 34 MB for Letter at 300 dpi, 135 MB at 600 dpi, plus 3 bytes per pixel for the samples. For example:

```csharp
using var document = new PrintDocument();
document.PrintPage += (s, e) => e.Graphics.DrawString("Hello", SystemFonts.DefaultFont, Brushes.Black, e.MarginBounds.Location);
document.PrintController = new PdfPrintController("hello.pdf") { Dpi = 200 };
document.Print();
```

### Custom controllers and the default controller

`PrintDocument.Print()` drives any `PrintController` through its public members only (`OnStartPrint`, `OnStartPage`,
`OnEndPage`, `OnEndPrint`, `IsPreview`), so a controller from another assembly works like the built-in ones. The
sequence is `OnStartPrint`, `BeginPrint`; per page `QueryPageSettings`, `OnStartPage` (its graphics becomes
`e.Graphics`), `PrintPage`, `OnEndPage`; then `EndPrint`, `OnEndPrint` (also when a handler throws or cancels).
`PrintPageGraphics` creates page bitmaps, page metafiles and page graphics with the geometry of the built-in
controllers. `PreviewPrintController` and `PdfPrintController` can be subclassed: `OnPageCompleted` is called for each
finished page and `OnDocumentCompleted` at the end.

`PrintingBackend.DefaultPrintControllerFactory` chooses the controller of a document whose `PrintController` was not
set. `Print()` calls it on every print (a `null` result uses the built-in `StandardPrintController`), so a server can
choose per request or session, for example to send a WinForms-style `document.Print()` to the browser. The
`PrintController` getter keeps returning the built-in default; a controller that was set always wins.

```csharp
class BrowserPrintController : PreviewPrintController
{
    protected override void OnPageCompleted(PreviewPageInfo page, PageSettings settings)
        => SendToBrowser(page.Image, page.PhysicalSize);   // stream each page as it is printed
}

static readonly AsyncLocal<PrintController> SessionController = new();

PrintingBackend.DefaultPrintControllerFactory = document => SessionController.Value;  // null: the default
```

### Printing backends

A backend derives from `PrintingBackend` and overrides what it supports; every member defaults to a machine with no
printers. `PrintingBackend.Register(backend)` installs it (`null` goes back to the platform default):

```csharp
class MyBackend : PrintingBackend
{
    public override IEnumerable<string> GetInstalledPrinters() => ["Office"];
    public override string GetDefaultPrinterName() => "Office";
    public override PrinterCapabilities GetPrinterCapabilities(string printerName) => ...;  // null: not a printer
    public override RectangleF? GetPrintableArea(PageSettings page) => ...;                 // null: the whole page
    public override PrintJob StartJob(PrintDocument document, PrintEventArgs e) => ...;     // StandardPrintController
}

PrintingBackend.Register(new MyBackend());
```

The backend is asked on every call (`InstalledPrinters`, the default printer, the capabilities of a printer), so it
can answer per user or session and does its own caching (the built-in backends keep the capabilities of a printer
for two seconds). A `PrintJob` returns the graphics of each page
(`PrintPageGraphics.FromImage(..., originAtPrintableArea: true)` gives the geometry of a printer) and sends or
discards the job in `EndJob`. The other members are `CreateMeasurementGraphics`, `IsDirectPrintingSupported` and the
DEVMODE/DEVNAMES methods.

## Metafile recording: EMF and EMF+

`Graphics.FromImage` on a `Metafile` created for recording writes the drawing (net8.0 to net10.0, by SDM's recorder):

- `EmfType.EmfPlusOnly`: EMF+ records ([MS-EMFPLUS]), as GDI+ writes them; SDM and GDI+ play them.
- `EmfType.EmfOnly`: GDI records only ([MS-EMF]), which GDI's `PlayEnhMetaFile` plays (and SDM).
- `EmfType.EmfPlusDual` (the default of the constructors without a type): both, the header says dual. GDI+ and SDM
  play the EMF+ records, GDI the GDI records.

The GDI records draw in the pixels of the reference device, a quarter of a pixel precise: fills as polygons and
Bézier paths with solid brushes or 8 x 8 pattern brushes (hatches); pens as the outline SDM computes for them (widths,
joins, caps, dashes, compound pens and custom caps exactly as SDM draws them), filled, and hairlines as cosmetic pens;
text as the outlines of its glyphs (no fonts are needed to play it); opaque upright images as `STRETCHDIBITS` (at most
the resolution they are drawn at); gradients, tiled textures and rotated images as a raster clipped to their shape
(gradients at most 150 dpi); the clip as a device region. GDI has no antialiasing and no transparency: a drawing with
translucent colours is written as an `ALPHABLEND` of its raster.

## Fonts

On net8.0 to net10.0 the installed fonts are found in the system font folders (fontconfig on Linux, `%WINDIR%\Fonts` and
the user font folder on Windows, the macOS font folders, `/System/Library/Fonts` on iOS, `/system/fonts` and
`/product/fonts` on Android). Applications can add their own fonts and aliases with `System.Drawing.Text.FontRegistry`
(an SDM extension; GDI+ has no equivalent):

```csharp
FontRegistry.AddFontFile("fonts/Selawik.ttf");      // also AddMemoryFont(bytes) and AddFontDirectory("fonts")
FontRegistry.AddAlias("Segoe UI", "Selawik");        // used when "Segoe UI" is not installed
FontRegistry.AddAlias("Tahoma", "Selawik", FontAliasMode.Always); // used even when it is
var font = new Font("Segoe UI", 9);                  // font.Name == "Selawik" when Segoe UI is missing
```

- Registered fonts are visible at once to `new Font(name, ...)`, `new FontFamily(name)`, `FontFamily.Families`,
  `InstalledFontCollection` and the font fallback (registered families are the last fallback fonts). Registration is
  thread-safe and works while other threads draw text; fonts cannot be unregistered (live `Font` objects use them).
- Aliases apply to lookups by name in the installed fonts and to the names of the fallback lists, not to
  `PrivateFontCollection`. The default `FontAliasMode.WhenMissing` substitutes only a missing family (like
  fontconfig's "prefer"); `Always` substitutes an installed one too. `RemoveAlias` removes one.
- The SVG renderer reads the installed families at its first text: register fonts before that.

Bundled fallback fonts: the library embeds Liberation Sans 2.1.5 (regular, bold, italic and bold italic; SIL Open Font
License 1.1, `Resources/LICENSE-LiberationFonts.txt`, shipped in the package), which is metric compatible with Arial
(same advance widths and vertical metrics). On systems without Arial (Linux, macOS, Android, iOS, containers) these
faces are added to the installed fonts and stand in for Arial, the generic sans-serif family and unknown names:
`new Font("Arial", 10).Name` and `new FontFamily("Arial").Name` are "Liberation Sans" there (through a predefined
`FontRegistry` alias that `AddAlias("Arial", ...)` replaces), like a GDI+ font substitution. Layout and measurements
match Arial; the glyph shapes and some kerning pairs differ slightly. "Arial Narrow" and light weights use the regular
face. Where Arial is installed (Windows) nothing changes. SDM does not ship Arial.

### Weight, letter spacing and line height

`Font` has three optional properties beyond System.Drawing.Common's, named as in CSS. `DrawString`, `MeasureString`,
`MeasureCharacterRanges`, `TextMeasurer` and `CssTextMeasurer` use them in both layout modes; a font without them measures
and draws as before.

| Property | Value | When it is not set |
|---|---|---|
| `Weight` | 1 to 1000 (400 regular, 700 bold); wins over `FontStyle.Bold` | the weight of the font's face |
| `LetterSpacing` | the space after each character, in the font's `Unit` | 0 |
| `LineHeight` | a multiple of the font size (`1.5F`); `Height` and `GetHeight` return it | the font's line spacing |

```csharp
using var font = new Font("Segoe UI", 12) { Weight = 600, LetterSpacing = 0.5F, LineHeight = 1.5F };
```

- Fonts do not change: the properties are set when a font is created. `Equals`, `GetHashCode`, `Clone`, `FontConverter`
  (`"Segoe UI, 12pt, weight=600, letterSpacing=0.5, lineHeight=1.5"`) and serialization include them.
  `new Font(prototype, style)` keeps them, but for the weight when the style turns bold on or off.
- Designers write `new Font(familyName, emSize, style, unit, gdiCharSet, gdiVerticalFont, weight, letterSpacing, lineHeight)`,
  0 for those that are not set. A font without any of them is written with the shortest constructor, as
  System.Drawing.Common's `FontConverter` does.
- `FontConverter` writes the family that was asked for (`OriginalFontName`) when it is not installed and another one is
  drawn, where System.Drawing.Common writes the family drawn: a form designed on Linux keeps its fonts.
- A variable font takes any weight of its range. Other families use the installed face that CSS font matching selects,
  Segoe UI Semibold for Segoe UI at 600; bold is simulated for 600 and more when the family has no such face.
- `CssTextOptions.LetterSpacing` and `LineHeight` win over those of the font when they are set.
- `GraphicsPath.AddString` takes a family and a style, not a `Font`: it does not have them. The conversion to
  System.Drawing.Common's `Font` loses them.

### Installed fonts: startup and memory

Hosts with hundreds of fonts and one process per user (WinForms-NT, Wisej) pay for fonts once per host, not per
process:

- **The font index is kept on disk.** A process indexes the installed fonts from their naming and metrics tables (no
  glyph data) and keeps the index in a cache file shared by the processes of the user:
  `$XDG_CACHE_HOME/systemdrawing-nt` (else `~/.cache/systemdrawing-nt`) on Linux, `~/Library/Caches/SystemDrawing-NT` on
  macOS, `%LOCALAPPDATA%\SystemDrawing-NT` on Windows (none on Android and iOS). The next processes read only the font
  files added or changed since (by size and modification time). There is one cache per set of font directories; a cache
  written by another build of SDM or damaged is rebuilt, the caches not written for 30 days are deleted, and a cache
  directory that cannot be written (a read-only home) is not used. The AppContext switch
  `System.Drawing.Managed.DisableFontIndexCache` (`true`) turns the cache off. Font files the cache does not have are
  read on up to four threads when there are 32 or more; `System.Drawing.Managed.DisableParallelFontScan` (`true`) reads
  them on one thread.
- **Names and metrics come from the index.** `FontFamily.Families`, `InstalledFontCollection`, `FontFamily.Name`,
  `GetName`, `GetEmHeight`, `GetCellAscent`, `GetLineSpacing` and `Font.Height` load no font file: a font list or a
  font dialog over every family costs no more than the index.
- **A font file is loaded when it draws.** The fallback for characters the font lacks reads a candidate's character
  map alone and loads the face only when it has the character. On Linux it tries the Latin and symbol fonts (Noto Sans,
  DejaVu Sans, Noto Sans Symbols, FreeSans) before the CJK collections and Unifont, so arrows and check marks do not load
  a 20 MB CJK collection.
- **Installed font files are memory-mapped**, read-only: they cost no private memory, their pages are shared by every
  process that uses the same font and read from disk only where the font is used. The character map and the layout
  tables (`cmap`, `GSUB`, `GPOS`, `GDEF`, `post`) are read in the mapping, not copied, the index keeps only the names
  that name a family or a style, and the Liberation Sans faces SDM carries for systems without Arial are used where
  the assembly is mapped. Fonts an application registers
  (`FontRegistry`) or loads into a `PrivateFontCollection` are read into memory instead, as a mapping keeps the file
  open (on Windows it could not be replaced or deleted).

## Text rendering

Text follows GDI+ by default, including its grid-fitting `TextRenderingHint`s (`SystemDefault`,
`SingleBitPerPixelGridFit`, `AntiAliasGridFit`, `ClearTypeGridFit`), which put every glyph on a whole pixel and so space
letters unevenly. The opt-in AppContext switch `System.Drawing.Managed.FractionalGridFitAdvances` keeps the hinted glyphs
and whole-pixel baselines of those hints but places the glyphs at fractional positions, as `AntiAlias` does: letter
spacing is even and `DrawString` matches `MeasureString` (and `MeasureCharacterRanges` keeps the fractional positions).
Set it at startup (read once), for example in the project file:

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.Drawing.Managed.FractionalGridFitAdvances" Value="true" />
</ItemGroup>
```

The same behavior is available per surface with the `Graphics.FractionalGridFitAdvances` property (an SDM extension;
its default is the switch, and it is saved and restored with `Save`/`Restore` and containers). It is the setting for
seamless zooming: text measurement and line breaking are already identical at every scale, and with fractional
positions the drawn text also scales linearly, whether the zoom is a `ScaleTransform` or a larger font, while the glyphs
stay hinted at the device size (sharp, not a stretched bitmap). For example, a zoomable surface:

```csharp
g.FractionalGridFitAdvances = true; // smooth text zoom on this Graphics only
g.ScaleTransform(zoom, zoom);       // lay out at 100%, zoom as a vector transform
```

`TextMeasurer` (an SDM extension) returns what `Graphics.MeasureString` returns, without a `Graphics`:

```csharp
SizeF size = TextMeasurer.MeasureString(text, font, maxWidth);        // pixels at 96 dpi
SizeF scaled = TextMeasurer.MeasureString(text, font, maxWidth, format, dpi: 144);
```

The result is that of a new `Graphics` of an image with that resolution: in pixels, with the process's default
`TextLayoutMode`. For another page unit, page scale or layout mode, and for a printer, measure with that `Graphics`.

### Color glyphs (emoji)

`DrawString` draws color glyphs in color, in both layout modes (GDI+ draws none of these in color: it fills the glyph's
outline with the brush; browsers and DirectWrite draw the colors, as SDM does):

- **Paint graphs** (`COLR` version 1, as in current Noto Color Emoji): solid fills, linear, radial and sweep gradients
  with their extend modes, glyph clips, clip boxes, transforms, the 28 composite and blend modes, and the variable
  paints of variable color fonts. Gradient stops are interpolated as Chromium does it; a test font with one glyph per
  feature matches Chromium's rendering to under one level per channel on average.
- **SVG glyphs** (OpenType `SVG` table, as in Twemoji and EmojiOne), drawn with SDM's SVG renderer: the glyph's element
  of its document (plain or gzip-compressed), with what it refers to. A large document (some emoji fonts have one of several
  megabytes for all their glyphs) is not parsed whole: each glyph is read from it with the elements it uses. `currentColor` is the text color.
- **Layered glyphs** (`COLR` version 0, as in Segoe UI Emoji): each layer glyph is filled with its palette color,
  layers with palette index 0xFFFF with the brush.
- **Color bitmaps** (`CBDT`/`CBLC`, as in older Noto Color Emoji, and `sbix`, as in Apple Color Emoji): the PNG image
  of the strike nearest the size, scaled to the em and placed by its bearings, in its own colors.

A glyph with a paint graph is drawn from it, else from its SVG document, its layers or its bitmap. Colors come from the
font's first `CPAL` palette; `CssTextOptions.FontPalette` selects another one (below). Paint graphs and SVG glyphs are
drawn into an image at the size of the text (cached per glyph and size) and placed like color bitmaps: crisp for
upright text, resampled when rotated. Glyphs that use the text color take the brush's color (black for other brushes).

A solid brush's alpha makes color glyphs translucent; measurement does not change (the `hmtx` advances). Faces with
color bitmaps and no outlines are not listed as families (GDI+ does not list them either), but font fallback uses them
for emoji.

### Subpixel (ClearType) text, text gamma and enhanced contrast

`ClearTypeGridFit` text is drawn as grayscale by default, as before. Three SDM extensions of `Graphics` (saved and
restored with `Save`/`Restore` and containers) draw it like Windows ClearType and DirectWrite:

- `Graphics.TextSubpixelOrder` (`None`, `Rgb`, `Bgr`): with `ClearTypeGridFit`, glyphs are rasterized at three times
  the horizontal resolution, filtered across subpixels with FreeType's default 5-tap LCD filter (8, 77, 86, 77, 8 / 256)
  and blended channel by channel over opaque pixels; pixels that are not opaque, non-solid brushes and `SourceCopy` get
  the grayscale coverage. TrueType glyphs are hinted vertically only (the instructions run with `GETINFO` reporting a
  version 40 ClearType rasterizer and the horizontal positions of the points are kept, like FreeType's v40 interpreter
  and DirectWrite) and placed at fractional horizontal positions (eighths of a pixel) on whole pixel rows.
- `Graphics.TextGamma` (1 to 3, default 1): each channel of glyph masks is blended as `((1 - a) d^(1/g) + a s^(1/g))^g`,
  the alpha correction of GDI's font smoothing (`SPI_GETFONTSMOOTHINGCONTRAST` / 1000): dark text on light backgrounds
  gets denser stems, light text on dark backgrounds thinner ones.
- `Graphics.TextEnhancedContrast` (0 to 10, default 0): DirectWrite's enhanced contrast for antialiased and ClearType
  text in a solid color. The coverage `a` of each pixel (each subpixel) becomes `a (k + 1) / (a k + 1)` before the blend
  and the gamma: partially covered pixels get darker, empty and full ones do not change. As in DirectWrite, `k` is the
  value times `c²` with `c` = 4 (0.75 - luminance of the text color) clamped to 0..1, so light text on dark backgrounds
  is not thickened.

With the defaults of `TextGamma` and `TextEnhancedContrast`, subpixel text has the weight and the color fringes of
Windows GDI+ ClearType (measured against GDI+ on Windows Server 2025: within about 5 % of its ink). Both settings only
make text heavier: gamma 1.2 adds about 8 % ink to black text on white, contrast 1 about 20 %, both together about 27 %.

```csharp
g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
g.TextSubpixelOrder = TextSubpixelOrder.Rgb; // an opaque surface on an RGB-stripe LCD at 100 %: like Windows ClearType
```

## Browser (CSS) text measurement

Text is measured like GDI+ by default: the default `StringFormat` widens the advances by GDI+'s tracking and pads each
line by 1/6 em, measured heights add 1/8 em, nothing is kerned and lines are spaced by the font's line spacing. A server
that generates HTML (Wisej) needs what the browser will render instead. `Graphics.TextLayoutMode` (an SDM extension)
switches a `Graphics` to the layout of a CSS inline formatting context as Chromium (the default) or Firefox does it:

```csharp
g.TextLayoutMode = TextLayoutMode.Css;                 // MeasureString, MeasureCharacterRanges, DrawString
SizeF size = g.MeasureString(text, font, maxWidth);    // = an element with white-space: pre-wrap, width: maxWidth px
```

or, for every `Graphics` (and `GraphicsPath.AddString`), at startup:

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.Drawing.Managed.TextLayoutMode" Value="Css" />
</ItemGroup>
```

The property is saved and restored with `Save`/`Restore` and containers. In `Css` mode a `Graphics` lays the text out
as `white-space: pre-wrap` (`pre` with `StringFormatFlags.NoWrap`), `overflow-wrap: break-word` and
`line-height: normal`; the size of the font is in CSS pixels (a pixel font's size, or 96 px per inch). The other
`StringFormat` settings (alignment, trimming, clipping, hotkey prefixes, tab stops, right-to-left) keep their GDI+
meaning.

`Graphics.CssTextOptions` (an SDM extension, `null` by default) sets the element's own CSS properties instead: its
`WhiteSpace`, `OverflowWrap`, `LineHeight`, `Platform` and `Browser` apply to `MeasureString`, `MeasureCharacterRanges` and
`DrawString` in `Css` mode, and are ignored in `Gdi` mode (see below for the spacing, breaking, justification and font
properties). A Wisej-style label, which the browser renders with
`white-space: normal`, measured with its hotkey `StringFormat`:

```csharp
g.TextLayoutMode = TextLayoutMode.Css;
g.CssTextOptions = new CssTextOptions
{
    WhiteSpace = CssWhiteSpace.Normal,                  // spaces collapse, as in "Save changes"
    LineHeight = CssLineHeight.Parse("1.2"),
};
using var format = new StringFormat { HotkeyPrefix = HotkeyPrefix.Show };
SizeF size = g.MeasureString("&Save  changes", font, new SizeF(maxWidth, 0), format);
```

The rules: `null` keeps `pre-wrap`, `break-word`, `line-height: normal`, `CssTextOptions.DefaultPlatform` and
`CssTextOptions.DefaultBrowser` (a new
`CssTextOptions` has the CSS initial values, `white-space: normal`); `StringFormatFlags.NoWrap` turns soft wrapping
off and keeps the white space processing (`normal` is laid out as `nowrap`, `pre-wrap` as `pre`, `pre-line` breaks at
line feeds only); hotkey prefixes are removed before white space collapses; the other `StringFormat` settings
(trimming, tab stops, alignment, `LineLimit`, clipping, the layout height) keep their GDI+ meaning. The setter copies
the options (one shared instance can be assigned on many threads; later changes to it need a new assignment), the
getter returns a copy, and `Save`/`Restore` and containers keep the value. `GraphicsPath.AddString` takes no
`Graphics` and keeps the defaults. Metafiles record the text, not its layout: an EMF+ `DrawString` record is laid out
by the graphics that plays it.

Servers that do not draw can use `CssTextMeasurer`, which also takes the CSS properties and returns the lines:

```csharp
CssTextMetrics m = CssTextMeasurer.Measure(text, font, maxWidth: 200, new CssTextOptions
{
    WhiteSpace = CssWhiteSpace.Normal,             // normal, nowrap, pre, pre-wrap, pre-line
    OverflowWrap = CssOverflowWrap.Normal,         // normal, break-word, anywhere
    LineHeight = CssLineHeight.Parse("1.2"),       // normal, a number, 20px, 120%
});
// m.Width, m.Height (CSS px), m.Lines: Start, Length, Width, Top, Height, Baseline
```

Another overload takes a layout area and a `StringFormat`, with its tab stops, trimming, hotkey prefixes, alignment and
flags. It measures as `Graphics.MeasureString` does with `TextLayoutMode.Css` and the same options at 96 dpi:

```csharp
format.SetTabStops(0, new float[] { 80, 120 });    // CSS px; tabs count where white space is preserved
var options = new CssTextOptions { WhiteSpace = CssWhiteSpace.PreWrap };
CssTextMetrics m = CssTextMeasurer.Measure(text, font, new SizeF(200, 0), format, options);
// also m.CharactersFitted, m.LinesFilled
```

What the CSS layout does differently from GDI+ (all measured on Chromium 153, see `tools/CssTextCompare`): no padding,
tracking or extra height; fractional advances (the font size truncated to 1/100 px) with kerning (GPOS, else the `kern`
table, whose value Chromium splits between the two glyphs) and the standard ligatures, but no kerning across a soft
wrap; synthetic bold and italic do not change the advances; `line-height: normal` is the font's `hhea` ascent, descent
and line gap (OS/2 typo metrics with USE_TYPO_METRICS) each rounded half up to whole pixels, numeric line heights are
truncated to 1/64 px; collapsible spaces are removed at the line ends and preserved ones hang at a soft wrap; tab stops
are every 8 spaces; line breaking is UAX #14 without breaks after "/" before letters (URLs and paths stay whole); a line
fits while its width, truncated to 1/64 px, exceeds the available width by at most 1/64 px; unconstrained widths are
rounded up to 1/64 px.

Chromium scales glyphs alike on Windows and on Linux without font hinting, except at sizes that are not multiples of
1/64 px (13.333 px = 10 pt), where FreeType truncates the size to 1/64 px (0.01% narrower). The default reproduces
Windows; `CssTextOptions.Platform` (default `CssTextOptions.DefaultPlatform`, AppContext switch
`System.Drawing.Managed.CssTextPlatform` = `Linux`) selects Linux. Chromium on the GitHub `ubuntu-latest` runner
uses hinted glyphs on whole pixels (whole-pixel widths, taller lines), which is not reproduced; the same Chromium build
with fontconfig hinting off lays text out like Windows.

### Spacing, breaking, justification and font properties

`CssTextOptions` also has these CSS properties. Each is off by default, and text laid out without it does not change:

| Property | CSS | Applies in |
|---|---|---|
| `LetterSpacing`, `WordSpacing` (CSS px) | `letter-spacing` (also turns the common ligatures off, as browsers do), `word-spacing` | `Css` mode |
| `WordBreak` | `word-break: break-all`, `keep-all` | `Css` mode |
| `Hyphens` | `hyphens: manual` (a line broken at a soft hyphen ends with a hyphen, which must fit), `none` (soft hyphens do not break) | `Css` mode |
| `TextAlign = Justify`, `TextJustify` | `text-align: justify`, `text-justify: auto`, `inter-word`, `inter-character`, `none` | `Css` mode |
| `TextDecorationSkipInk` | `text-decoration-skip-ink: auto`: underlines are cut around descenders | both modes |
| `FontFeatureSettings` | `font-feature-settings`, e.g. `"smcp", "tnum" 1, "liga" 0` | both modes |
| `FontVariationSettings` | `font-variation-settings`, e.g. `"wght" 537, "wdth" 87.5` (any axis value, clamped to the axis range) | both modes |
| `FontPalette` | `font-palette`: `CssFontPalette.Normal`, `Light`, `Dark`, or `FromPalette(index, overrideColors)` (`@font-palette-values`) | both modes |

```csharp
g.TextLayoutMode = TextLayoutMode.Css;
g.CssTextOptions = new CssTextOptions
{
    WhiteSpace = CssWhiteSpace.Normal,
    TextAlign = CssTextAlign.Justify,
    Hyphens = CssHyphens.Manual,
    LetterSpacing = 0.5F,
    FontFeatureSettings = "\"tnum\"",
};
g.DrawString(text, font, Brushes.Black, new RectangleF(0, 0, 300, 200));
```

The font properties choose or draw glyphs and apply to the default `Gdi` layout too: a `Graphics` with
`CssTextOptions = new CssTextOptions { FontPalette = CssFontPalette.Dark }` draws the emoji of a font's dark palette in
GDI+ layout. In `Gdi` mode, text with features set is shaped with them (without the ligatures browsers turn on by
default). The layout properties (spacing, `WordBreak`, `Hyphens`, justification) are `Css` mode only.

Two defaults differ from CSS so that existing text does not change: `Hyphens` is `null` (a soft hyphen breaks a line
without showing a hyphen, as before; CSS's initial value is `manual`) and `TextDecorationSkipInk` is `None` (CSS's is
`auto`). Justified lines are the lines that wrap; the last line of a paragraph, lines ending at a line feed and lines
with an ellipsis keep the `StringFormat` alignment. The gaps of skip-ink underlines are those of Chromium (a tenth of the
font size, at most 13 px, around each glyph's ink); the underline itself keeps SDM's position and thickness. Invalid
feature or variation settings are ignored, as in CSS.

These properties are compared with Chromium in `tools/CssTextCompare/features` (`CssTextFeatureTests`): 120 cases of
spacing, word breaking, hyphens, features, variations and justification place every character on Chromium's line and
within 0.5 px, and palettes and skip-ink underlines are compared with Chromium's pixels.

### Firefox

`CssTextOptions.Browser` (default `CssTextOptions.DefaultBrowser`, AppContext switch
`System.Drawing.Managed.CssTextBrowser` = `Firefox`) selects the browser engine; the platform stays a separate choice
(`Platform`: Firefox on Windows or on Linux). A server that knows each session's browser passes the matching options
per measurement; in Wisej, from the user agent of the session (Firefox user agents contain `Firefox/`, Chromium ones
`Chrome/` or `Edg/`):

```csharp
static readonly CssTextOptions ChromiumLabel = new() { WhiteSpace = CssWhiteSpace.Normal };
static readonly CssTextOptions FirefoxLabel = new() { WhiteSpace = CssWhiteSpace.Normal, Browser = CssBrowser.Firefox };

CssTextOptions options = userAgent.Contains("Firefox/") ? FirefoxLabel : ChromiumLabel;
CssTextMetrics m = CssTextMeasurer.Measure(text, font, maxWidth, options);   // or g.CssTextOptions = options
```

The shared instances are read-only by convention (they may be used on many threads). What the Firefox layout does
differently from the Chromium one (measured on Firefox 155, see `tools/CssTextCompare`):

- Positions are app units, 1/60 px. The font size is rounded to app units (13.333 px = 800/60 px); on Linux FreeType
  rounds it to 1/64 px (853/64). Each glyph advance is rounded to app units (Arial 9 px "e", 5.0054 px, is 5 px:
  ten of them are 50 px wide, 50.0625 in Chromium), the kerning included; a `kern` table pair is scaled before it is
  split between the two glyphs. Each word is shaped on its own (a space is not kerned with its neighbours), and a
  pair split by a soft wrap keeps its kerning. Unconstrained widths are not rounded up.
- Synthetic bold widens each glyph: on Windows by 0.25 + 0.75 x size / 48 px rounded to app units (0.5 px at 16 px,
  size / 48 from 48 px; the glyphs of a monospaced font keep their advances, only the space widens), on Linux by the
  size / 48 truncated to 1/64 px. Synthetic italic does not change the advances.
- `line-height: normal`: on Windows the ascent and descent rounded and the line gap rounded up (Arial 9 px: 8 + 2 + 1 =
  11 px, Chromium 10); on Linux the ascent and descent rounded up as FreeType grid-fits them (Arial 16 px: 15 + 4 = 19
  px), without line gap, at least the `OS/2` typo line height (USE_TYPO_METRICS fonts round their typo ascent and
  descent). Numbers and lengths are rounded to app units (13.333 px x 1.2 = 16 px, Chromium 15.984375).
- Line breaking: Firefox breaks after "/" before a letter (`https://|example.com/|path`, `slash/|separated`; not
  before a digit: `1/2`), after a hyphen before a digit (`2024-|01-|02`, but `-5` stays whole), after `!`, `|`, `}`
  and `:` before `\`. A line fits while its width in app units does not exceed the width rounded to app units. A
  preserved tab does not hang: a line ends before a tab whose stop is beyond the width.

Accuracy on the 2528 cases of `tools/CssTextCompare` (8 font families with regular, bold, italic and synthetic styles,
9-48 px including 13.333 px, single lines, kerning and ligature pairs, line feeds, wrapping in 20-400 px, white-space,
long words, CJK, line heights), the same font files in every engine. The table was measured with an Arial family that
the Liberation Sans family of the cases has since replaced; the 368 cases of that family are measured again in
Chromium on Linux only (the other browser golden files leave them out until they are measured there):

| Comparison | Same line breaks | Width and height within 0.5 px | Width exact (1/64 px) | Height exact | Max width / height difference |
|---|---|---|---|---|---|
| SDM default (GDI+) vs Chromium Windows | 72.8% | 0.1% | 0.2% | 0.6% | 564 / 1727 px |
| SDM `GenericTypographic` vs Chromium Windows | 88.9% | 27.9% | 39.1% | 2.0% | 554 / 961 px |
| SDM Css vs Chromium Windows | 99.9% | 99.9% | 99.9% | 100% | 3.1 / 0 px |
| SDM Css (`Linux`) vs Chromium Linux, no font hinting | 99.9% | 99.9% | 99.9% | 100% | 3.1 / 0 px |
| SDM Css vs Chromium Linux, no font hinting | 99.9% | 99.8% | 98.1% | 100% | 3.1 / 0 px |
| Chromium Linux (hinted, GitHub runner) vs no hinting | 92.9% | 29.4% | 7.5% | 87.4% | 53 / 160 px |
| SDM Css `Firefox` vs Firefox Windows | 100% | 99.96% | 99.96% | 100% | 3.1 / 0 px |
| SDM Css `Firefox` (`Linux`) vs Firefox Linux | 99.96% | 99.96% | 99.96% | 100% | 1 / 0 px |
| SDM Css (Chromium) vs Firefox Windows | 94.9% | 67.3% | 57.5% | 75.5% | 519 / 144 px |
| Firefox vs Chromium, Windows | 94.8% | 67.3% | 56.9% | 75.5% | 519 / 144 px |
| Firefox Linux vs Firefox Windows | 99.6% | 44.5% | 86.2% | 49.4% | 8.7 / 58 px |
| Firefox Linux (full hinting) vs Firefox Linux | 92.6% | 31.8% | 8.9% | 97.3% | 53 / 160 px |

The remaining differences: a character the font lacks is drawn with another fallback font (one case in each browser),
and with `overflow-wrap` the browsers may break inside a ligature (Chromium reshapes the parts, Firefox splits its
advance) where SDM breaks before it (one case each). Firefox on Linux uses the unhinted advances with the default
fontconfig settings of the GitHub runner (hinting off makes no difference); with full hinting (fontconfig `hintfull`)
its widths snap to whole pixels, which is not reproduced. Probed outside the cases and not reproduced: a 17.3 px font
scales like 17.316 px in Firefox (unexplained; 10.1, 13.333 and 15.7 px are exact), and Firefox on Linux rounds the
ascent or descent of two probed sizes (21.333 and 26.667 px) differently where the scaled value is within 1/64 px of a
whole pixel. The SVG renderer is not affected (it has its own
browser-like layout).

The harness (`tools/CssTextCompare`): `cases.js` writes the cases, `measure-browser.js` measures them in Chromium or
Firefox through Playwright (Chromium on Linux without hinting: `BROWSER_ARGS=--font-render-hinting=none`),
`probe-browser.js` probes the rules in detail (line-height, glyph advances, break opportunities, line fitting), `sdm/`
measures in SDM (`gdi`, `typographic`, `css` with `CSS_PLATFORM` and `CSS_BROWSER`; `breaks`, `metrics` for the
probes), `compare.js` writes the report
(`report.md` is the latest), `make-golden.js` the golden files of the unit tests (`golden/`), `make-fonts.py` the
renamed font subsets (`fonts/`).

## Markdown and HTML

`Graphics.DrawMarkdown` and `DrawHtml` (SDM extensions) draw formatted text the way `DrawString` draws plain text:
headings, lists, tables, quotes, code, links and images, wrapped to the width of a rectangle. The parsers, the CSS and
the layout are SDM's own; there is no browser and no other package behind them.

```csharp
using System.Drawing.Markup;

graphics.DrawMarkdown("# Order 10248\n\nShips **today**.\n\n- Queso Cabrales\n- Mozzarella", font, bounds);
graphics.DrawHtml("<p>Total <b style='color: #b91c1c'>440.00</b></p>", font, bounds);
SizeF size = graphics.MeasureMarkdown(text, font, width);
```

A control keeps a `MarkupDocument`, which it lays out once and draws many times:

```csharp
var document = MarkupDocument.FromMarkdown(text, font, new MarkupStyle { LinkColor = Color.Teal });
SizeF size = document.Layout(width);                // no Graphics needed
SizeF natural = document.LayoutMaxContent();        // or in the width of the content, when nothing needs to wrap
document.Draw(graphics, location);

document.Append(" more text");                      // Markdown that arrives in parts: only its end is parsed again
MarkupLink? link = document.GetLinkAt(point);       // the application opens it
document.Select(start, length);                     // GetPositionAt, GetWordAt and GetTextBounds give the positions
string selected = document.GetText(start, length);
```

- `MarkupStyle` has the colors, the font of code, a style sheet of the application (`StyleSheet`), right-to-left text and
  `ImageResolver`, which returns the image of a source. Nothing is ever loaded from the disk or the network, and links
  are only reported. An image that arrives later goes in with `SetImage`.
- The fenced code blocks named in `MarkupStyle.ObjectNames` are left to the application: `Objects` has their text and
  the place to show a chart, a card or a control in, of the size the application gives.
- `MarkupStyle.CodeHighlighter` colors code, and `MarkupStyle.TagHandlers` shows tags of the application: see below.
- The font size is in CSS pixels; `Scale` is the units of the drawing per CSS pixel (1.5 on a display at 150 %).
- Metafiles, PDF pages and printed pages get text and shapes, with the text where the screen has it. Metafiles record it
  as EMF+ text; other players than SDM lay that text out themselves, so words can be slightly off in them.

The application can color code. SDM has no rules for any language: the function gets the language (`cs` for ` ```cs `) and
the code, in Markdown and in the `<pre><code class="language-cs">` of HTML, and returns the parts that look different. The
text stays the same, so it wraps, selects and copies as before:

```csharp
style.CodeHighlighter = (language, code) => language != "cs" ? null        // null: as without the function
    : Regex.Matches(code, @"\b(class|return|var)\b").Cast<Match>()
        .Select(m => new MarkupHighlight(m.Index, m.Length, Color.Blue, FontStyle.Bold));
```

It can also show tags of its own, in HTML and in Markdown, by their name:

```csharp
// Hello <mention id="5">Ann</mention>, sales are <spark values="1,4,2"/> today.
style.TagHandlers["mention"] = tag => MarkupTagContent.FromText("@" + tag.Text, "color: teal; font-weight: bold");
style.TagHandlers["spark"] = tag => MarkupTagContent.FromObject(new SizeF(60, 14), tag.Attributes["values"]);
```

- `FromContent` keeps what is between the tags, with a style; `FromText` and `FromHtml` show something else instead. All
  three are text of the document, and the rules of the style sheets for the name of the tag apply to them.
- `FromObject` leaves room, in the line or as a block. The application draws in it, or puts a control there: it is in
  `Objects`, as the fenced blocks of `ObjectNames` are.
- A handler that returns null leaves the tag as it is without one.
- In Markdown a tag begins and ends in one paragraph, heading or table cell. Without its end it is text, and so are the
  tags that have no handler.

Markdown is CommonMark's blocks and inlines with GitHub's tables, task lists, strikethrough and bare links. HTML in
Markdown is shown as text, except the tags of `TagHandlers`; link reference definitions (`[a]: url`) are not
supported. HTML has the elements of documents and mail, `<style>` and `style` with type, class, id, attribute and
structural selectors, `!important`, fonts, colors, margins, padding, borders, widths, lists, tables with spans and
collapsed borders, `inline-block` and flexbox (`flex`, `flex-wrap`, `gap`, `order`, `justify-content`, `align-items`,
`align-self`, `align-content`). `tests/System.Drawing.Markup.Tests` compares pages and the sizes of snippets with those
of Chromium.

Not supported: scripts, forms, `grid`, `float`, `position`, `transform`, multiple columns, background images, shadows,
`max-height`, `aspect-ratio`, `object-fit`, percentage heights, `block-size` and `inline-size`, `text-indent`,
`word-spacing`, `text-align: justify`, small caps, `table-layout: fixed`, `zoom`, `::before` and `::after`, viewport
units, CSS variables, `calc()`, `min()` and `max()`. The conditions of `@media` rules other than the type of the medium
are not looked at. `inline-table` is laid out as a block and `inline-grid` as text. A block that is not in a line or a flex container grows with its content when its `height` is
less. An image is not stretched to the height of a flex row. An image that is not there yet and has a height takes its
place as one that is, where a browser shows the alternative text of an image it cannot load.

Code is in the font browsers use for `monospace` on the system (Consolas on Windows, Menlo on macOS, the one of
fontconfig on Linux) unless `MarkupStyle.MonospaceFontFamily` is set.

## Fluent drawing

The namespace `System.Drawing.Fluent` (an SDM extension) has the methods of `Graphics` and `GraphicsPath` as extension
methods that return the object they are called on, so that calls can be chained. Code sees them only with the `using`;
the methods of `Graphics` and `GraphicsPath` themselves do not change.

```csharp
using System.Drawing.Fluent;

graphics
    .SmoothingMode(SmoothingMode.AntiAlias)
    .Rectangle(Brushes.LightBlue, bounds)           // a brush fills
    .Rectangle(pen, bounds)                         // a pen draws the outline
    .Isolate(g => g.Translate(100, 100).Rotate(30).Line(pen, 0, 0, 50, 0))
    .Text("Hello", font, Brushes.Black, 30, 30);

using GraphicsPath path = new GraphicsPath().Line(10, 10, 60, 10).Arc(corner, 270, 90).Close();
```

| Group | Methods |
|---|---|
| Pen or brush | `Rectangle`, `Rectangles`, `RoundedRectangle`, `Ellipse`, `Pie`, `Polygon`, `ClosedCurve`, `Path` |
| Pen | `Line`, `Lines`, `Arc`, `Bezier`, `Beziers`, `Curve` |
| Brush | `Region`; `Background(color)` is `Clear` |
| Content | `Text`, `Image`, `Icon`, `Markdown`, `Html` |
| Transform | `Translate`, `Rotate`, `Scale` |
| Clip | `ClipTo` intersects the clip with a rectangle, region or path, `ClipOut` takes one out of it |
| State | `Isolate(g => ...)` saves the state, draws and restores the state, also after an exception |
| Settings | the name of the property: `SmoothingMode(...)`, `TextRenderingHint(...)`, `InterpolationMode(...)`... |
| `GraphicsPath` | the shapes, `Text`, `Append`, `Start` and `Close` (a figure), `FillMode(...)` |

They take the parameters of the methods they call, except the `DrawImage` overloads with a callback. `Clip(region)`
replaces the clip, as the property does.

## Texture brushes with hard pixel edges

GDI+ samples a `TextureBrush` bilinearly, whatever the `InterpolationMode` of the graphics, and so does SDM by
default: an enlarged or rotated brush image is smoothed. `TextureBrush.InterpolationMode` (an SDM extension; GDI+ has
no equivalent) changes that for one brush:

```csharp
using var brush = new TextureBrush(tile) { InterpolationMode = InterpolationMode.NearestNeighbor };
brush.ScaleTransform(8, 8);
graphics.FillRectangle(brush, bounds);              // every texel is a sharp 8 x 8 square
```

`NearestNeighbor` gives every pixel of a fill the color of the one nearest texel: for pixel art, tile maps, enlarged
patterns and checkerboards. Every other value samples bilinearly; the default is `Bilinear`. `Clone` keeps the mode.
The property applies to fills drawn on a raster; metafile, PDF and SVG output do not record it.

## Pixel offset

By default anti-aliased fills sample pixel centres at half-pixel positions, whatever `PixelOffsetMode` says; this keeps
the rendering of existing applications unchanged. GDI+ instead lets `PixelOffsetMode` decide: with `None`/`Default` it
samples at whole-pixel positions, so its anti-aliased edges (rounded rectangles, ellipses, paths) fall about half a pixel
differently. To match GDI+ exactly, turn on `StrictPixelOffset`: per `Graphics` (`graphics.StrictPixelOffset = true`), for
the process (`Graphics.DefaultStrictPixelOffset = true` at startup), or with the AppContext switch
`System.Drawing.Managed.StrictPixelOffset`:

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.Drawing.Managed.StrictPixelOffset" Value="true" />
</ItemGroup>
```

## Crisp rounded rectangles

`DrawRoundedRectangle` centers the outline on the rectangle, as GDI+ does, so an anti-aliased outline with an even pen
width has a soft line along each straight edge. `CrispRoundedRectangles` (beyond GDI+, off by default) draws the outline
inside the rectangle instead, with crisp straight edges for every integer pen width, and anti-aliases the corners of
`DrawRoundedRectangle` and `FillRoundedRectangle` whatever the `SmoothingMode`. The outline then has the bounds of the
filled shape, so it also changes with odd pen widths: it no longer reaches past the right and bottom edges. Like
`StrictPixelOffset` it is set per `Graphics` (`graphics.CrispRoundedRectangles = true`), for the process
(`Graphics.DefaultCrispRoundedRectangles = true` at startup), or with the AppContext switch
`System.Drawing.Managed.CrispRoundedRectangles`.

## Glows and additive colors

Two properties of `Graphics` (beyond GDI+, off by default) draw light:

```csharp
g.AdditiveBlending = true;                    // Colors add up, as light does.
g.BlurRadius = 6;                             // The standard deviation of the blur, in world units.
g.DrawLine(wide, 20, 20, 300, 90);            // The glow ...
g.BlurRadius = 0;
g.DrawLine(thin, 20, 20, 300, 90);            // ... and the line.
```

- `BlurRadius` blurs everything that is filled, stroked or written, with any brush. The clip applies after the blur.
  Images, color glyphs and `Clear` stay sharp.
- `AdditiveBlending` adds the color to the pixels, at most 255 per channel (`SKBlendMode.Plus` in SkiaSharp,
  `plus-lighter` in CSS). It applies to shapes, text and images, whatever the `CompositingMode`.

`Save` and `Restore` include both. Metafiles, PDF pages and printers do not support them. Many or large glows are the main
case for [the GPU package](Gpu/README.md#whole-pictures).

## Memory

SDM keeps no pools of its own, runs no timer and never starts a garbage collection. Bitmap memory and temporary
buffers come from the runtime's `ArrayPool<T>.Shared`, which sizes and trims itself.
Drawn text keeps its rasterized glyphs in a cache of at most 32 MB (enough for text in many sizes and sub-pixel
positions, such as zooming or animations; only what is used is held); glyphs not used for 60 s are dropped the next
time the cache stores something:
`System.Drawing.Managed.GlyphMaskCacheBytes` sets the limit in bytes. Installed fonts are memory-mapped and their index
is cached on disk, so fonts cost little private memory per process (see "Installed fonts: startup and memory"). Details:
`docs/rewrite/CONCURRENCY.md`.

## Android and iOS (Mono)

.NET for Android and iOS run the library on Mono. Mono's JIT compiles only part of the `Vector128` API to vector
instructions, so on Mono the engine keeps the vector kernels made of operations it does compile (float arithmetic,
conversions, comparisons, integer additions, bitwise operations) and runs the others in their scalar form. The
default Android Release build precompiles only the SDK's startup profile, so the engine itself is JIT-compiled at run
time. For drawing and imaging work, precompile everything with LLVM:

```xml
<PropertyGroup Condition="'$(Configuration)' == 'Release'">
  <RunAOTCompilation>true</RunAOTCompilation>
  <AndroidEnableProfiledAot>false</AndroidEnableProfiledAot>
  <EnableLLVM>true</EnableLLVM>
</PropertyGroup>
```

Measured on an Android 15 x86_64 emulator (.NET 10), full AOT with LLVM against the default build: JPEG decode 2.7
times faster, load-resize-save 6 times, resize 1.9 times, text 1.5 times, hatch fills 13 times, ellipses and scenes
1.2 to 1.3 times; the app is larger (every assembly precompiled) and builds take longer. Full AOT without LLVM
(`EnableLLVM=false`) is not recommended: Mono then reports vectors as not accelerated, and JPEG, resizing, rotation
and text were slower than in the default build.

## Breaking changes

The new SDM is a general-purpose System.Drawing replacement; behaviour that only served Wisej.NET was
removed or generalised:

- **`SystemIcons` returns `Icon` objects** (as System.Drawing.Common does) instead of the theme icon names
  `"icon-application"`, `"icon-error"`, and so on. Code that used the strings as theme icon names must use its own
  names. `SystemIcons.WinLogo` and `SystemIcons.GetStockIcon` are new.
- **`FontConverter`** behaves like System.Drawing.Common at design time: `GetProperties` returns the `Font`
  properties sorted by `Name`, `Size`, `Unit` (no renamed "Family" property over `OriginalFontName`), and
  `CreateInstance` reads `Name` (not `OriginalFontName`), with the defaults "Tahoma", 8 points, `GraphicsUnit.Point`
  (not "Arial", 13 pixels), and no longer resets the edited property to an empty font first.
- **System.Drawing.Common no longer flows to applications.** The package has no System.Drawing.Common dependency, and
  its targets give System.Drawing.Common the extern alias `sdc` (see
  [Using SDM in WinForms and WPF applications](#using-sdm-in-winforms-and-wpf-applications)). Applications that used
  System.Drawing.Common types through SDM's dependency reference the package themselves.

## Building and testing

The library targets `net48`, `net8.0` to `net10.0` and `net8.0-windows` to `net10.0-windows`; restoring it needs the .NET
10 SDK (it builds every target; the -windows targets and `net48` build on Linux and macOS too). With an older SDK build
the targets it knows: `dotnet build System.Drawing.Managed.csproj -c Release -p:TargetFrameworks=net10.0`.

- `.github/workflows/publish.yml` (manual runs, with the version) builds the library and the MCP server, packs
  `System.Drawing.Managed.nuspec` with `nuget.exe pack` and pushes IceTeaGroup.SystemDrawing-NT (formerly SystemDrawing-NT) to nuget.org with trusted publishing
  (`NuGet/login`, no API key; policy: `iceteagroup/System.Drawing.Managed`, workflow `publish.yml`, environment `nuget`,
  the repository variable `NUGET_USER` naming the nuget.org account that owns it); pushing a tag `v<version>` does the
  same with that version. It publishes only a tested source: run `tools/test-release.sh` first and merge its record (below); a manual
  run can go without in an emergency ("Publish without tests"). `System.Drawing.Managed.Tests.sln` has
  the library and the xunit test projects (`tests/System.Drawing.*.Tests`).
- The test projects are run by hand, without `Category=Benchmark`; no workflow runs them. `tools/test-release.sh` runs
  them all and records the result in `tests/release-tests.txt` (`--no-record`: only runs them). One project:
  `dotnet test tests/System.Drawing.Svg.Tests -c Release -f net10.0 --filter "Category!=Benchmark"`.
- The package carries a portable `.pdb` beside each assembly, with the source files in it (no Source Link: the public
  repository's commits are snapshots, so source URLs could not match them); the build is deterministic in GitHub Actions.
- The net8.0 and later targets are trimmable and Native AOT compatible (trim and AOT analyzers on, no warnings). The
  `Font.FromLogFont(object)` and `Font.ToLogFont(object)` overloads need run-time code generation, and the `GetProperties`
  of `FontConverter` and `ImageConverter` use reflection, as System.Drawing.Common's do; they are annotated. The trim and
  AOT analyzer warnings (IL2xxx, IL3050, IL3051) and nullable warnings are errors in the library's build.
- The public API is checked against `PublicAPI/` (Microsoft.CodeAnalysis.PublicApiAnalyzers); a public member that is not
  in the baseline (RS0016 and related) fails the build; see
  [tools/PublicApi/README.md](tools/PublicApi/README.md) to update it.

## License

System.Drawing.Managed is licensed under the [MIT License](LICENSE.txt). Copyright (c) Ice Tea Group LLC. The NuGet
package declares it (license expression `MIT`) and carries the text as `LICENSE.txt`.

## Third-party code

The engine (imaging, codecs, drawing, text, SVG, metafiles) is our own code, but for the JPEG XL decoder. Third-party
material in the library:

- source files of the public API (enumerations, converters, `SystemBrushes`, `SystemPens` and other small types) and most
  of the exception messages (`Resources/SR.resx`), adapted from .NET's System.Drawing.Common (.NET Foundation, MIT);
- `SystemFonts.cs`, adapted from Mono (Novell, MIT);
- the JPEG XL decoder (`NET/System/Drawing/Engine/Codecs/Jxl`), ported from libjxl (the JPEG XL Project Authors, BSD);
- parts of the XML documentation of the public API, taken or adapted from Microsoft's .NET API reference
  (CC BY 4.0).

`THIRD-PARTY-NOTICES.txt` lists the files and carries the notices; it is shipped in the package.

Third-party data embedded in the library: the Liberation Sans fonts (SIL Open Font License 1.1,
`Resources/LICENSE-LiberationFonts.txt`) and the word lists of the dictionary-based line breaking of Thai, Lao, Khmer
and Myanmar, derived from ICU's dictionary sources (`thaidict.txt`, `laodict.txt`, `khmerdict.txt`,
`burmesedict.txt` of ICU release-76-1; Unicode License v3 with the notices of the lists,
`Resources/LICENSE-Unicode-ICU-dictionaries.txt`; generated by `tools/Engine/Dictionaries`). Both license files are
shipped in the package. Text of these scripts has no spaces between words: SDM breaks lines at the word boundaries of
a dictionary-based segmentation (maximal matching with lookahead, our own implementation tuned against Chromium) in
the CSS and the GDI+ layouts; the lists are loaded when such text is first laid out.

## Authors

Created by **Gianluca Pivato** ([Ice Tea Group](https://iceteagroup.com)), developed together with **Claude**
(Anthropic's AI model). See [AUTHORS.md](AUTHORS.md).

Copyright (c) Ice Tea Group LLC. MIT license ([LICENSE.txt](LICENSE.txt)).
