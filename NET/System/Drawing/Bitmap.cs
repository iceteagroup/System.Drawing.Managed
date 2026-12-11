// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Versioning;

namespace System.Drawing
{
	/// <summary>
	/// Encapsulates a bitmap, which consists of the pixel data for a graphics image and its attributes.
	/// </summary>
	[Serializable]
	public partial class Bitmap : Image
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class using an existing image.
		/// </summary>
		/// <param name="original">The source image to create the bitmap from.</param>
		public Bitmap(Image original)
			: this(original, (original ?? throw new ArgumentNullException(nameof(original))).Width, original.Height)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class from a stream containing image data.
		/// </summary>
		/// <param name="stream">The stream containing image data.</param>
		public Bitmap(Stream stream)
			: this(stream, false)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref='Bitmap'/> class from the specified data
		/// </summary>
		/// <param name="stream">The stream containing image data.</param>
		/// <param name="useEmbeddedColorManagement">
		/// <c>true</c> to convert the colors to sRGB from the color management information embedded in the data stream (an ICC profile, the CICP colors of AVIF and HEIC, PNG gamma and chromaticities); otherwise, <see langword="false" /> (the colors load unchanged unless the <c>System.Drawing.Managed.UseEmbeddedColorManagement</c> switch is on).
		/// </param>
		public Bitmap(Stream stream, bool useEmbeddedColorManagement)
			: base(DecodeBitmapStream(stream ?? throw new ArgumentNullException(nameof(stream)), useEmbeddedColorManagement))
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class from a file on disk.
		/// </summary>
		/// <param name="filename">The path to the image file.</param>
		public Bitmap(string filename)
			: this(filename, false)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class from a file on disk.
		/// </summary>
		/// <param name="filename">The path to the image file.</param>
		/// <param name="useIcm"><c>true</c> to convert the colors to sRGB from the color management information embedded in the file (an ICC profile, the CICP colors of AVIF and HEIC, PNG gamma and chromaticities); otherwise, <see langword="false" /> (the colors load unchanged unless the <c>System.Drawing.Managed.UseEmbeddedColorManagement</c> switch is on).</param>
		/// <exception cref="ArgumentException">The file does not exist or is not a valid image, as GDI+ reports it.</exception>
		public Bitmap(string filename, bool useIcm)
			: base(DecodeFile(filename, useIcm))
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class with the specified size.
		/// </summary>
		/// <param name="original">The source image to create the bitmap from.</param>
		/// <param name="newSize">The size to which the image should be resized.</param>
		public Bitmap(Image original, Size newSize)
			: this(original, newSize.Width, newSize.Height)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class from an image scaled to the specified size.
		/// </summary>
		/// <param name="original">The source image to create the bitmap from.</param>
		/// <param name="width">The width of the new bitmap.</param>
		/// <param name="height">The height of the new bitmap.</param>
		/// <remarks>
		/// Like GDI+, the bitmap is 32bpp ARGB and the image is drawn into it with the default <see cref="Graphics"/>
		/// settings (bilinear interpolation, transparent outside the image).
		/// </remarks>
		public Bitmap(Image original, int width, int height)
			: base(CreateScaled(original ?? throw new ArgumentNullException(nameof(original)), width, height))
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class from a resource in the specified assembly.
		/// </summary>
		/// <param name="type">The type in the assembly where the resource is located.</param>
		/// <param name="resource">The name of the resource.</param>
		public Bitmap(Type type, string resource)
			: base(DecodeBitmapData(ReadResource(type, resource), false))
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class with the specified size.
		/// </summary>
		/// <param name="width">The width, in pixels.</param>
		/// <param name="height">The height, in pixels.</param>
		public Bitmap(int width, int height)
			: this(width, height, PixelFormat.Format32bppArgb)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class with the specified width and height,
		/// using the specified pixel format.
		/// </summary>
		/// <param name="width">The width, in pixels.</param>
		/// <param name="height">The height, in pixels.</param>
		/// <param name="format">The pixel format of the new bitmap.</param>
		/// <exception cref="ArgumentException">The size is not positive or too large, or the format is not a pixel format.</exception>
		public Bitmap(int width, int height, PixelFormat format)
			: base(Allocate(width, height, format))
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class with the specified size and with the resolution
		/// of the specified <see cref="Graphics"/> object.
		/// </summary>
		/// <param name="width">The width, in pixels.</param>
		/// <param name="height">The height, in pixels.</param>
		/// <param name="g">The <see cref="Graphics"/> object that specifies the resolution for the new bitmap.</param>
		/// <remarks>Like GDI+, the bitmap is 32bpp premultiplied ARGB.</remarks>
		public Bitmap(int width, int height, Graphics g)
			: base(Allocate(width, height, PixelFormat.Format32bppPArgb, (g ?? throw new ArgumentNullException(nameof(g))).DpiX, g.DpiY))
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class with the specified size, pixel format, and pixel
		/// data. The bitmap uses the memory at <paramref name="scan0"/> directly: it must stay allocated (and must not
		/// move) for the lifetime of the bitmap; drawing, <see cref="SetPixel"/> and <see cref="LockBits(Rectangle, ImageLockMode, PixelFormat)"/> change it.
		/// </summary>
		/// <param name="width">The width, in pixels.</param>
		/// <param name="height">The height, in pixels.</param>
		/// <param name="stride">The byte offset between rows; a multiple of four.</param>
		/// <param name="format">The pixel format of the data.</param>
		/// <param name="scan0">The address of the first row, or <see cref="IntPtr.Zero"/> to let the bitmap allocate its memory.</param>
		public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr scan0)
			: base(Wrap(width, height, stride, format, scan0))
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class over a pixel buffer, which it owns.
		/// </summary>
		/// <param name="raster">The pixels.</param>
		internal Bitmap(PixelBuffer raster)
			: base(raster)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Bitmap"/> class from a decoded file.
		/// </summary>
		/// <param name="data">The decoded file.</param>
		internal Bitmap(DecodedImageData data)
			: base(data)
		{
		}

		private Bitmap(SerializationInfo info, StreamingContext context)
			: base(info, context)
		{
		}

		/// <summary>
		/// Creates a copy of the section of this <see cref="Bitmap"/>
		/// defined by <paramref term="rect"/> with a specified <see cref="PixelFormat"/>.
		/// </summary>
		/// <param name="rect">Defines the portion of this <see cref="Bitmap"/> to copy. Coordinates are relative to this <see cref="Bitmap"/>.</param>
		/// <param name="format">The pixel format for the new <see cref="Bitmap"/>. This must specify a value that begins with Format.</param>
		/// <returns>The new cloned bitmap.</returns>
		public Bitmap Clone(RectangleF rect, PixelFormat format)
			=> this.Clone(Rectangle.Truncate(rect), format);

		/// <summary>
		/// Creates a copy of the section of this <see cref="Bitmap"/>
		/// defined by <paramref term="rect"/> with a specified <see cref="PixelFormat"/>.
		/// </summary>
		/// <param name="rect">Defines the portion of this <see cref="Bitmap"/> to copy. Coordinates are relative to this <see cref="Bitmap"/>.</param>
		/// <param name="format">The pixel format for the new <see cref="Bitmap"/>. This must specify a value that begins with Format.</param>
		/// <returns>The new cloned bitmap.</returns>
		/// <exception cref="OutOfMemoryException">The rectangle is empty or outside the bitmap, as GDI+ reports it
		/// (<see cref="System.Runtime.InteropServices.ExternalException"/> on .NET 10 and later).</exception>
		public Bitmap Clone(Rectangle rect, PixelFormat format)
		{
			PixelBuffer source = this.Raster;
			if (rect.Width <= 0 || rect.Height <= 0 || rect.X < 0 || rect.Y < 0
				|| (long)rect.X + rect.Width > source.Width || (long)rect.Y + rect.Height > source.Height)
			{
				throw GdiPlusStatus.OutOfMemory();
			}

			if (!IsValidFormat(format) && format != PixelFormat.DontCare)
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter, nameof(format));
			}

			PixelBuffer clone = PixelOperations.Clone(source, rect, format == PixelFormat.DontCare ? PixelLayout.Undefined : (PixelLayout)format);
			return new Bitmap(clone);
		}

		/// <summary>
		/// Returns the color of the specified pixel in this <see cref="Bitmap"/>.
		/// </summary>
		/// <param name="x">The x-coordinate of the pixel to get.</param>
		/// <param name="y">The y-coordinate of the pixel to get.</param>
		/// <returns>A <see cref="Color"/> structure that represents the color of the specified pixel.</returns>
		/// <exception cref="ArgumentOutOfRangeException">The coordinates are outside the bitmap.</exception>
		/// <exception cref="ArgumentException">The format is 16bpp greyscale, which GDI+ cannot read per pixel.</exception>
		/// <exception cref="InvalidOperationException">The bitmap is locked by <see cref="LockBits(Rectangle, ImageLockMode, PixelFormat)"/>.</exception>
		public Color GetPixel(int x, int y)
		{
			PixelBuffer buffer = this.Raster;
			CheckPixelAccess(buffer, x, y);
			return Color.FromArgb(unchecked((int)PixelOperations.GetPixel(buffer, x, y)));
		}

		/// <summary>
		/// Sets the color of the specified pixel in this <see cref="Bitmap"/>.
		/// </summary>
		/// <param name="x">The x-coordinate of the pixel to set.</param>
		/// <param name="y">The y-coordinate of the pixel to set.</param>
		/// <param name="color">The color to assign to the specified pixel.</param>
		/// <exception cref="InvalidOperationException">The format is indexed, or the bitmap is locked.</exception>
		public void SetPixel(int x, int y, Color color)
		{
			PixelBuffer buffer = this.WritableRaster;
			if (PixelLayoutInfo.IsIndexed(buffer.Layout))
			{
				throw new InvalidOperationException("SetPixel is not supported for images with indexed pixel formats.");
			}

			CheckPixelAccess(buffer, x, y);
			PixelOperations.SetPixel(buffer, x, y, unchecked((uint)color.ToArgb()));
		}

		/// <summary>
		/// Locks a portion of the bitmap for direct pixel manipulation.
		/// </summary>
		/// <param name="rect">The region of the bitmap to lock.</param>
		/// <param name="flags">The access level (read/write) for the locked region.</param>
		/// <param name="format">The pixel format of the locked data. The pixels are converted from and to the bitmap's own format.</param>
		/// <returns>A <see cref="BitmapData"/> object representing the locked region.</returns>
		/// <remarks>
		/// As in GDI+, when <paramref name="format"/> is the bitmap's own format, <see cref="BitmapData.Scan0"/> points into
		/// the bitmap's memory (no copy: writes change the bitmap even with a read-only lock); otherwise it points to a
		/// converted copy that <see cref="UnlockBits(BitmapData)"/> converts back when the mode includes
		/// <see cref="ImageLockMode.WriteOnly"/>.
		/// <para>While the bitmap is locked, the members that read or replace its pixels (<see cref="GetPixel"/>,
		/// <see cref="SetPixel"/>, <c>Save</c>, <c>Clone</c>, <c>MakeTransparent</c>,
		/// <c>RotateFlip</c>, a new <see cref="Graphics"/>) throw <see cref="InvalidOperationException"/>. A
		/// <see cref="Graphics"/> created before the call is not stopped: SDM does not refuse its drawing while the bitmap
		/// is locked (whether GDI+ does is not verified), and what it draws may be overwritten by the locked data when
		/// <see cref="UnlockBits(BitmapData)"/> writes it back. Dispose such a
		/// <see cref="Graphics"/>, or draw before locking, when the result matters.</para>
		/// </remarks>
		public BitmapData LockBits(Rectangle rect, ImageLockMode flags, PixelFormat format)
			=> this.LockBits(rect, flags, format, new BitmapData());

		/// <summary>
		/// Locks a portion of the bitmap for direct pixel manipulation.
		/// </summary>
		/// <param name="rect">The region of the bitmap to lock.</param>
		/// <param name="flags">The access level (read/write) for the locked region. <see cref="ImageLockMode.UserInputBuffer"/> uses the buffer supplied in <paramref name="bitmapData"/>.</param>
		/// <param name="format">The pixel format of the locked data. The pixels are converted from and to the bitmap's own format.</param>
		/// <param name="bitmapData">A <see cref="BitmapData"/> that contains information about the lock operation.</param>
		/// <returns>A <see cref="BitmapData"/> object representing the locked region.</returns>
		/// <exception cref="ArgumentException">The rectangle, mode or format is not valid.</exception>
		/// <exception cref="InvalidOperationException">The bitmap is already locked.</exception>
		public BitmapData LockBits(Rectangle rect, ImageLockMode flags, PixelFormat format, BitmapData bitmapData)
		{
			Arguments.ThrowIfNull(bitmapData);

			// Not Raster: PixelLock.Lock refuses a locked bitmap after the checks of the rectangle, mode and format.
			PixelBuffer buffer = this.RasterForLock((flags & ImageLockMode.WriteOnly) != 0);
			if (!IsValidFormat(format))
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter, nameof(format));
			}

			PixelLock pixelLock = PixelLock.Lock(
				buffer,
				rect,
				(LockModeKind)flags,
				(PixelLayout)format,
				bitmapData.Scan0,
				bitmapData.Stride);
			bitmapData.Lock = pixelLock;
			bitmapData.Owner = this;
			bitmapData.Scan0 = pixelLock.Scan0;
			bitmapData.Stride = pixelLock.Stride;
			bitmapData.Width = rect.Width;
			bitmapData.Height = rect.Height;
			bitmapData.PixelFormat = format;
			return bitmapData;
		}

		/// <summary>
		/// Unlocks the previously locked region of the bitmap and updates the bitmap with any changes made to the pixel data.
		/// </summary>
		/// <param name="bitmapdata">The <see cref="BitmapData"/> object representing the locked region.</param>
		/// <exception cref="ExternalException">The data does not hold a lock of this bitmap (for example, it was already unlocked).</exception>
		public void UnlockBits(BitmapData bitmapdata)
		{
			Arguments.ThrowIfNull(bitmapdata);
			PixelLock? pixelLock = bitmapdata.Lock;
			if (pixelLock == null || !pixelLock.IsActive || bitmapdata.Owner != this)
			{
				throw new ExternalException("A generic error occurred in GDI+.");
			}

			bitmapdata.Lock = null;
			pixelLock.Unlock();
		}

		/// <summary>
		/// Makes the default transparent color, which is the pixel at the bottom left corner, transparent in the bitmap.
		/// </summary>
		public void MakeTransparent()
		{
			PixelBuffer buffer = this.Raster;
			uint color = PixelOperations.DefaultTransparentColor(buffer);

			// GDI+ leaves a bitmap whose corner pixel is already transparent unchanged.
			if ((color >> 24) < 255)
			{
				return;
			}

			this.MakeTransparent(Color.FromArgb(unchecked((int)color)));
		}

		/// <summary>
		/// Makes the specified color transparent in the bitmap.
		/// </summary>
		/// <param name="transparentColor">The color to make transparent.</param>
		/// <remarks>Like GDI+, the bitmap becomes <see cref="PixelFormat.Format32bppArgb"/>.</remarks>
		public void MakeTransparent(Color transparentColor)
		{
			PixelBuffer buffer = this.WritableRaster;
			if (buffer.Layout == PixelLayout.Format32bppArgb)
			{
				// in place, so the memory (and any Graphics drawing into it) stays the same.
				uint key = unchecked((uint)transparentColor.ToArgb()) & 0x00FFFFFF;
				for (int y = 0; y < buffer.Height; y++)
				{
					Span<uint> row = MemoryMarshal.Cast<byte, uint>(buffer.Row(y));
					for (int x = 0; x < row.Length; x++)
					{
						if ((row[x] & 0x00FFFFFF) == key)
						{
							row[x] = 0;
						}
					}
				}

				return;
			}

			this.ReplaceRaster(PixelOperations.MakeTransparent(buffer, unchecked((uint)transparentColor.ToArgb())));
		}

		/// <summary>
		/// Converts the current image to grayscale in place, preserving the alpha channel.
		/// </summary>
		/// <remarks>SDM extension. The luminance uses the ITU-R BT.709 weights.</remarks>
		public void MakeGrayscale()
		{
			PixelBuffer buffer = this.WritableRaster;
			if (PixelLayoutInfo.IsIndexed(buffer.Layout))
			{
				uint[] palette = buffer.Palette!;
				for (int i = 0; i < palette.Length; i++)
				{
					palette[i] = Gray(palette[i]);
				}

				return;
			}

			uint[] row = new uint[buffer.Width];
			for (int y = 0; y < buffer.Height; y++)
			{
				PixelConverter.ToArgb(buffer.Layout, buffer.Row(y), 0, buffer.PaletteSpan, row);
				for (int x = 0; x < row.Length; x++)
				{
					row[x] = Gray(row[x]);
				}

				PixelConverter.FromArgb(row, buffer.Layout, buffer.Row(y), 0, null);
			}
		}

		/// <summary>
		/// Sets the resolution for this <see cref="Bitmap"/>.
		/// </summary>
		/// <param name="xDpi">The horizontal resolution, in dots per inch, of the <see cref="Bitmap"/>.</param>
		/// <param name="yDpi">The vertical resolution, in dots per inch, of the <see cref="Bitmap"/>.</param>
		/// <exception cref="ArgumentException">A resolution is not positive.</exception>
		public void SetResolution(float xDpi, float yDpi)
		{
			if (!(xDpi > 0) || !(yDpi > 0) || !MathCompat.IsFinite(xDpi) || !MathCompat.IsFinite(yDpi))
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter);
			}

			PixelBuffer buffer = this.RasterForMetadata;
			buffer.DpiX = xDpi;
			buffer.DpiY = yDpi;
		}

		private static uint Gray(uint argb)
		{
			uint r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
			uint l = ((r * 2126) + (g * 7152) + (b * 722) + 5000) / 10000;
			return (argb & 0xFF000000) | (l * 0x010101);
		}

		private static void CheckPixelAccess(PixelBuffer buffer, int x, int y)
		{
			if ((uint)x >= (uint)buffer.Width)
			{
				throw new ArgumentOutOfRangeException(nameof(x), "Parameter must be positive and < Width.");
			}

			if ((uint)y >= (uint)buffer.Height)
			{
				throw new ArgumentOutOfRangeException(nameof(y), "Parameter must be positive and < Height.");
			}

			if (buffer.Layout == PixelLayout.Format16bppGrayScale)
			{
				// GDI+ cannot convert 16bpp greyscale pixels to ARGB.
				throw new ArgumentException(ImageCodecs.InvalidParameter);
			}
		}

		private static bool IsValidFormat(PixelFormat format) => format switch
		{
			PixelFormat.Format1bppIndexed or PixelFormat.Format4bppIndexed or PixelFormat.Format8bppIndexed or
			PixelFormat.Format16bppGrayScale or PixelFormat.Format16bppRgb555 or PixelFormat.Format16bppRgb565 or
			PixelFormat.Format16bppArgb1555 or PixelFormat.Format24bppRgb or PixelFormat.Format32bppRgb or
			PixelFormat.Format32bppArgb or PixelFormat.Format32bppPArgb or PixelFormat.Format48bppRgb or
			PixelFormat.Format64bppArgb or PixelFormat.Format64bppPArgb => true,
			_ => false,
		};

		private static PixelBuffer Allocate(int width, int height, PixelFormat format, float dpiX = 96f, float dpiY = 96f)
		{
			if (width <= 0 || height <= 0 || width > PixelBuffer.MaxDimension || height > PixelBuffer.MaxDimension
				|| !IsValidFormat(format) || (long)PixelLayoutInfo.Stride((PixelLayout)format, width) * height > ArrayCompat.MaxLength)
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter);
			}

			return new PixelBuffer(width, height, (PixelLayout)format) { DpiX = dpiX, DpiY = dpiY };
		}

		private static PixelBuffer Wrap(int width, int height, int stride, PixelFormat format, IntPtr scan0)
		{
			if (scan0 == IntPtr.Zero)
			{
				return Allocate(width, height, format);
			}

			if (width <= 0 || height <= 0 || width > PixelBuffer.MaxDimension || height > PixelBuffer.MaxDimension
				|| !IsValidFormat(format) || stride % 4 != 0)
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter);
			}

			try
			{
				return new PixelBuffer(width, height, (PixelLayout)format, scan0, stride);
			}
			catch (Exception e) when (e is ArgumentException or OverflowException)
			{
				// GDI+ status InvalidParameter, also for a size whose byte count does not fit (checked size math).
				throw new ArgumentException(ImageCodecs.InvalidParameter, e);
			}
		}

		/// <summary>
		/// Creates the pixels of the <see cref="Bitmap(Image, int, int)"/> constructor: the image resized, or a
		/// metafile played at the requested size, as GDI+ does (an SVG image is rendered at that size too).
		/// </summary>
		private static PixelBuffer CreateScaled(Image original, int width, int height)
			=> original switch
			{
				Metafile metafile => metafile.Rasterize(width, height),
				Svg.SvgImage svg => svg.Rasterize(width, height),
				_ => Scale(original.Raster, width, height),
			};

		/// <summary>
		/// Creates a <see cref="Bitmap"/> from a Windows handle to an icon.
		/// </summary>
		/// <param name="hicon">A handle to an icon.</param>
		/// <returns>The <see cref="Bitmap"/> that this method creates.</returns>
		/// <exception cref="PlatformNotSupportedException">Not on Windows: there are no icon handles.</exception>
		public static Bitmap FromHicon(IntPtr hicon)
		{
			if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
			{
				throw new PlatformNotSupportedException("Icon handles (HICON) exist only on Windows.");
			}

			return GdiHandles.FromHicon(hicon);
		}

		/// <summary>
		/// Creates a handle to an icon from this <see cref="Bitmap"/>. The caller frees it with the Windows
		/// <c>DestroyIcon</c> function.
		/// </summary>
		/// <returns>A Windows handle to an icon with the same image as the <see cref="Bitmap"/>.</returns>
		/// <exception cref="PlatformNotSupportedException">Not on Windows: there are no icon handles.</exception>
		public IntPtr GetHicon()
		{
			if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
			{
				throw new PlatformNotSupportedException("Icon handles (HICON) exist only on Windows.");
			}

			return GdiHandles.ToHicon(this);
		}

		/// <summary>
		/// Creates the thumbnail of <see cref="Image.GetThumbnailImage"/>: <paramref name="original"/> scaled to the given
		/// size in a 32bpp premultiplied ARGB bitmap, the format GDI+ returns (real GDI+ 10.0.26100, corpus cases
		/// codecs/thumbnail-exif-*).
		/// </summary>
		/// <param name="original">The image, or a bitmap of its embedded thumbnail.</param>
		/// <param name="width">The width of the thumbnail.</param>
		/// <param name="height">The height of the thumbnail.</param>
		/// <returns>The thumbnail.</returns>
		internal static Bitmap CreateThumbnail(Image original, int width, int height)
		{
			PixelBuffer pixels = original switch
			{
				Metafile metafile => Premultiplied(metafile.Rasterize(width, height)),
				Svg.SvgImage svg => Premultiplied(svg.Rasterize(width, height)),
				_ => Scale(original.Raster, width, height, premultiplied: true),
			};
			return new Bitmap(pixels);

			static PixelBuffer Premultiplied(PixelBuffer raster)
			{
				try
				{
					return PixelOperations.ConvertTo(raster, PixelLayout.Format32bppPArgb);
				}
				finally
				{
					raster.Release();
				}
			}
		}

		/// <summary>
		/// Draws <paramref name="source"/> into a new 32bpp ARGB (or premultiplied ARGB) buffer of the given size, like
		/// GDI+'s DrawImage.
		/// </summary>
		private static PixelBuffer Scale(PixelBuffer source, int width, int height, bool premultiplied = false)
		{
			PixelBuffer result = Allocate(width, height, premultiplied ? PixelFormat.Format32bppPArgb : PixelFormat.Format32bppArgb);
			try
			{
				Matrix3x2 deviceToSource = Matrix3x2.CreateScale((float)source.Width / width, (float)source.Height / height);
				using ImageSampler sampler = new(source, new RectangleF(0, 0, source.Width, source.Height), deviceToSource, InterpolationKind.Default);
				for (int y = 0; y < height; y++)
				{
					Span<uint> row = MemoryMarshal.Cast<byte, uint>(result.Row(y));
					sampler.Sample(y, 0, row);
					if (!premultiplied)
					{
						PixelConverter.UnpremultiplyInPlace(row);
					}
				}

				return result;
			}
			catch
			{
				// The pooled pixels of the new bitmap must not be lost when the sampler fails.
				result.Release();
				throw;
			}
		}

		/// <summary>
		/// Reads and decodes a file for the <see cref="Bitmap(string)"/> constructors: unlike
		/// <see cref="Image.FromFile(string)"/>, GDI+ reports a missing or invalid file here with
		/// <see cref="ArgumentException"/>.
		/// </summary>
		private static DecodedImageData DecodeFile(string filename, bool useEmbeddedColorManagement)
		{
			Arguments.ThrowIfNull(filename);
			byte[]? data;
			DecodedImageData? jpeg;
			try
			{
				// Unbuffered: the file is read straight into the array that holds it (pooled for large JPEG files).
				using FileStream file = new(Path.GetFullPath(filename), FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1);
				data = ReadForDecode(file, useEmbeddedColorManagement, out jpeg);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter, e);
			}

			return data is null ? jpeg! : DecodeBitmapData(data, useEmbeddedColorManagement);
		}

		private static byte[] ReadResource(Type type, string resource)
		{
			Arguments.ThrowIfNull(type);
			Arguments.ThrowIfNull(resource);
			using Stream stream = type.Module.Assembly.GetManifestResourceStream(type, resource)
				?? type.Assembly.GetManifestResourceStream(resource)
				?? throw new ArgumentException($"Resource '{resource}' cannot be found in class '{type}'.");
			return ReadStream(stream);
		}
	}
}
