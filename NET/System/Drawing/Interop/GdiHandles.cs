// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Imaging;
using System.Drawing.Interop;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace System.Drawing;

/// <summary>
/// The Windows handles of SDM objects, with the Win32 GDI, USER and shell functions alone (no GDI+ and no
/// System.Drawing.Common): bitmaps (HBITMAP), icons (HICON), regions (HRGN), fonts (HFONT), the halftone palette,
/// device contexts of 32 bits-per-pixel DIB sections, and the screen.
/// </summary>
/// <remarks>
/// Pixels move between SDM bitmaps and top-down 32 bits-per-pixel DIB sections (B, G, R, A bytes), whose rows have no
/// padding.
/// </remarks>
[SupportedOSPlatform("windows6.1")]
internal static unsafe class GdiHandles
{
	/// <summary>The raster operation of <c>BitBlt</c> that copies the source.</summary>
	internal const uint SrcCopy = 0x00CC0020;

	private const int LogPixelsX = 88;
	private const int LogPixelsY = 90;
	private const uint DibRgbColors = 0;
	private const uint ObjFont = 6;
	private const uint ImageBitmap = 0;
	private const uint LrCreateDibSection = 0x2000;
	private const int SFalse = 1;

	private static readonly object PaletteLock = new();
	private static IntPtr halftonePalette;

	/// <summary>Gets the vertical resolution of the screen (the system DPI).</summary>
	/// <returns>The resolution.</returns>
	internal static float ScreenDpi()
	{
		IntPtr screen = GetDC(IntPtr.Zero);
		if (screen == IntPtr.Zero)
		{
			return 96F;
		}

		try
		{
			int dpi = GetDeviceCaps(screen, LogPixelsY);
			return dpi > 0 ? dpi : 96F;
		}
		finally
		{
			ReleaseDC(IntPtr.Zero, screen);
		}
	}

	/// <summary>Returns the halftone palette of GDI+ as a GDI palette (created once, shared, never freed).</summary>
	/// <returns>The HPALETTE.</returns>
	internal static IntPtr HalftonePalette()
	{
		lock (PaletteLock)
		{
			if (halftonePalette == IntPtr.Zero)
			{
				uint[] colors = GifHalftonePalette.CreatePalette();
				byte* buffer = stackalloc byte[4 + (colors.Length * 4)];
				((ushort*)buffer)[0] = 0x300;
				((ushort*)buffer)[1] = (ushort)colors.Length;
				for (int i = 0; i < colors.Length; i++)
				{
					byte* entry = buffer + 4 + (i * 4);
					entry[0] = (byte)(colors[i] >> 16);
					entry[1] = (byte)(colors[i] >> 8);
					entry[2] = (byte)colors[i];
					entry[3] = 0;
				}

				halftonePalette = CreatePalette(buffer);
			}

			return halftonePalette;
		}
	}

	/// <summary>Creates a GDI bitmap of a bitmap blended over a background color, as GDI+ does (premultiplied alpha).</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="background">The background color (its alpha is kept: <c>Color.FromArgb(0)</c> keeps the transparency).</param>
	/// <returns>The HBITMAP, a 32 bits-per-pixel DIB section.</returns>
	internal static IntPtr ToHbitmap(Bitmap bitmap, Color background)
	{
		int width = bitmap.Width, height = bitmap.Height;
		IntPtr hbitmap = CreateDib(width, height, out byte* bits);
		try
		{
			uint ba = background.A;
			uint br = background.R * ba / 255, bg = background.G * ba / 255, bb = background.B * ba / 255;
			ReadPixels(bitmap, PixelFormat.Format32bppPArgb, bits);
			for (long i = 0, n = (long)width * height * 4; i < n; i += 4)
			{
				uint a = bits[i + 3], rest = 255 - a;
				bits[i] = (byte)(bits[i] + ((bb * rest) / 255));
				bits[i + 1] = (byte)(bits[i + 1] + ((bg * rest) / 255));
				bits[i + 2] = (byte)(bits[i + 2] + ((br * rest) / 255));
				bits[i + 3] = (byte)(a + ((ba * rest) / 255));
			}

			return hbitmap;
		}
		catch
		{
			DeleteObject(hbitmap);
			throw;
		}
	}

	/// <summary>Copies a GDI bitmap into a new bitmap (32 bits per pixel without alpha, at the screen resolution).</summary>
	/// <param name="hbitmap">The HBITMAP (not selected into a device context).</param>
	/// <param name="hpalette">The palette of a device-dependent bitmap of 8 bits per pixel or less, or zero.</param>
	/// <returns>The bitmap.</returns>
	/// <exception cref="ArgumentException"><paramref name="hbitmap"/> is not a bitmap.</exception>
	internal static Bitmap FromHbitmap(IntPtr hbitmap, IntPtr hpalette)
	{
		if (!TryGetBitmapSize(hbitmap, out int width, out int height, out _))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(hbitmap));
		}

		Bitmap bitmap = new(width, height, PixelFormat.Format32bppRgb);
		try
		{
			float dpi = ScreenDpi();
			bitmap.SetResolution(dpi, dpi);
			byte[] pixels = ReadBits(hbitmap, width, height, hpalette);
			fixed (byte* p = pixels)
			{
				for (long i = 3; i < pixels.Length; i += 4)
				{
					p[i] = 255;
				}

				WritePixels(bitmap, PixelFormat.Format32bppRgb, p);
			}

			return bitmap;
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}
	}

	/// <summary>Loads a bitmap resource of a module.</summary>
	/// <param name="hinstance">The module.</param>
	/// <param name="name">The resource name.</param>
	/// <returns>The bitmap.</returns>
	/// <exception cref="ArgumentException">The module has no such bitmap.</exception>
	internal static Bitmap FromResource(IntPtr hinstance, string name)
	{
		IntPtr hbitmap = LoadImageW(hinstance, name, ImageBitmap, 0, 0, LrCreateDibSection);
		if (hbitmap == IntPtr.Zero)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(name));
		}

		try
		{
			return FromHbitmap(hbitmap, IntPtr.Zero);
		}
		finally
		{
			DeleteObject(hbitmap);
		}
	}

	/// <summary>Creates an icon of a bitmap: a 32 bits-per-pixel color image with alpha, and a mask of its transparent pixels.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <returns>The HICON; the caller frees it with <c>DestroyIcon</c>.</returns>
	internal static IntPtr ToHicon(Bitmap bitmap)
	{
		int width = bitmap.Width, height = bitmap.Height;
		IntPtr color = CreateDib(width, height, out byte* bits);
		IntPtr mask = IntPtr.Zero;
		try
		{
			ReadPixels(bitmap, PixelFormat.Format32bppArgb, bits);

			// The mask: 1 bit per pixel, rows of whole 16-bit words, 1 where the pixel is transparent.
			int maskStride = ((width + 15) / 16) * 2;
			byte[] maskBits = new byte[(long)maskStride * height];
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					if (bits[((((long)y * width) + x) * 4) + 3] == 0)
					{
						maskBits[(y * maskStride) + (x >> 3)] |= (byte)(0x80 >> (x & 7));
					}
				}
			}

			fixed (byte* m = maskBits)
			{
				mask = CreateBitmap(width, height, 1, 1, m);
			}

			IconInfo info = new() { IsIcon = 1, Mask = mask, Color = color };
			IntPtr hicon = CreateIconIndirect(&info);
			return hicon != IntPtr.Zero ? hicon : throw new Win32Exception(Marshal.GetLastWin32Error());
		}
		finally
		{
			DeleteObject(color);
			if (mask != IntPtr.Zero)
			{
				DeleteObject(mask);
			}
		}
	}

	/// <summary>
	/// Copies the image of an icon into a new 32 bits-per-pixel ARGB bitmap: the alpha of a 32 bits-per-pixel color
	/// image, else the mask (and for a monochrome icon, black and white with its transparent pixels).
	/// </summary>
	/// <param name="hicon">The HICON.</param>
	/// <returns>The bitmap.</returns>
	/// <exception cref="ArgumentException"><paramref name="hicon"/> is not an icon.</exception>
	internal static Bitmap FromHicon(IntPtr hicon)
	{
		IconInfo info;
		if (!GetIconInfo(hicon, &info))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(hicon));
		}

		try
		{
			byte[] pixels;
			int width, height;
			if (info.Color != IntPtr.Zero && TryGetBitmapSize(info.Color, out width, out height, out int depth))
			{
				pixels = ReadBits(info.Color, width, height, IntPtr.Zero);
				bool alpha = false;
				if (depth == 32)
				{
					for (long i = 3; i < pixels.Length && !alpha; i += 4)
					{
						alpha = pixels[i] != 0;
					}
				}

				if (!alpha)
				{
					byte[] mask = ReadBits(info.Mask, width, height, IntPtr.Zero);
					for (long i = 0; i < pixels.Length; i += 4)
					{
						// The mask is white (1) where the icon is transparent.
						pixels[i + 3] = mask[i] != 0 ? (byte)0 : (byte)255;
					}
				}
			}
			else if (TryGetBitmapSize(info.Mask, out width, out int doubleHeight, out _))
			{
				// A monochrome icon: the AND mask above the XOR image.
				height = doubleHeight / 2;
				byte[] both = ReadBits(info.Mask, width, doubleHeight, IntPtr.Zero);
				int half = width * height * 4;
				pixels = new byte[half];
				for (int i = 0; i < half; i += 4)
				{
					bool and = both[i] != 0, xor = both[half + i] != 0;
					byte v = xor && !and ? (byte)255 : (byte)0;
					pixels[i] = pixels[i + 1] = pixels[i + 2] = v;
					pixels[i + 3] = and && !xor ? (byte)0 : (byte)255;
				}
			}
			else
			{
				throw new ArgumentException("Parameter is not valid.", nameof(hicon));
			}

			Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
			try
			{
				float dpi = ScreenDpi();
				bitmap.SetResolution(dpi, dpi);
				fixed (byte* p = pixels)
				{
					WritePixels(bitmap, PixelFormat.Format32bppArgb, p);
				}

				return bitmap;
			}
			catch
			{
				bitmap.Dispose();
				throw;
			}
		}
		finally
		{
			if (info.Color != IntPtr.Zero)
			{
				DeleteObject(info.Color);
			}

			if (info.Mask != IntPtr.Zero)
			{
				DeleteObject(info.Mask);
			}
		}
	}

	/// <summary>Frees an icon handle.</summary>
	/// <param name="hicon">The HICON.</param>
	internal static void FreeIcon(IntPtr hicon) => DestroyIcon(hicon);

	/// <summary>Extracts the shell's icon of a file (its own icon, or the icon of the files of its type).</summary>
	/// <param name="filePath">The full path of the file.</param>
	/// <returns>The image of the icon, or <see langword="null"/>.</returns>
	internal static Bitmap? ExtractAssociatedIcon(string filePath)
	{
		const int MaxPath = 260;
		char* path = stackalloc char[Math.Max(MaxPath, filePath.Length + 1)];
		for (int i = 0; i < filePath.Length; i++)
		{
			path[i] = filePath[i];
		}

		path[filePath.Length] = '\0';
		ushort index = 0;
		IntPtr hicon = ExtractAssociatedIconW(IntPtr.Zero, path, &index);
		if (hicon == IntPtr.Zero)
		{
			return null;
		}

		try
		{
			return FromHicon(hicon);
		}
		finally
		{
			DestroyIcon(hicon);
		}
	}

	/// <summary>Extracts an icon of a file with the shell (<c>SHDefExtractIcon</c>) at a size.</summary>
	/// <param name="filePath">The path of the file.</param>
	/// <param name="id">The index of the icon (positive) or its resource identifier (negative).</param>
	/// <param name="size">The size.</param>
	/// <returns>The image of the icon, or <see langword="null"/> when the file has no such icon.</returns>
	/// <exception cref="IOException">The file could not be read.</exception>
	internal static Bitmap? ExtractIcon(string filePath, int id, int size)
	{
		IntPtr hicon = IntPtr.Zero;
		int result = SHDefExtractIconW(filePath, id, 0, &hicon, null, (uint)size);
		if (result == SFalse || (result >= 0 && hicon == IntPtr.Zero))
		{
			return null;
		}

		if (result < 0)
		{
			throw new IOException($"The icon {id} of '{filePath}' could not be extracted.", result);
		}

		try
		{
			return FromHicon(hicon);
		}
		finally
		{
			DestroyIcon(hicon);
		}
	}

	/// <summary>Creates a GDI region of the scans of a region (in device pixels).</summary>
	/// <param name="device">The region in device coordinates.</param>
	/// <returns>The HRGN; the caller frees it with <c>DeleteObject</c>.</returns>
	internal static IntPtr ToHrgn(Region device)
	{
		RectangleF[] scans;
		using (Matrix identity = new())
		{
			scans = device.GetRegionScans(identity);
		}

		// RGNDATAHEADER (32 bytes), then the rectangles (left, top, right, bottom).
		byte[] data = new byte[32 + (scans.Length * 16)];
		fixed (byte* p = data)
		{
			int* header = (int*)p;
			header[0] = 32;
			header[1] = 1;
			header[2] = scans.Length;
			header[3] = scans.Length * 16;
			int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
			int* rects = (int*)(p + 32);
			for (int i = 0; i < scans.Length; i++)
			{
				RectangleF r = scans[i];
				int l = (int)Math.Round(r.Left), t = (int)Math.Round(r.Top), rr = (int)Math.Round(r.Right), b = (int)Math.Round(r.Bottom);
				rects[(i * 4) + 0] = l;
				rects[(i * 4) + 1] = t;
				rects[(i * 4) + 2] = rr;
				rects[(i * 4) + 3] = b;
				left = Math.Min(left, l);
				top = Math.Min(top, t);
				right = Math.Max(right, rr);
				bottom = Math.Max(bottom, b);
			}

			if (scans.Length > 0)
			{
				header[4] = left;
				header[5] = top;
				header[6] = right;
				header[7] = bottom;
			}

			IntPtr hrgn = ExtCreateRegion(IntPtr.Zero, (uint)data.Length, p);
			return hrgn != IntPtr.Zero ? hrgn : throw new Win32Exception(Marshal.GetLastWin32Error());
		}
	}

	/// <summary>Creates a region of the rectangles of a GDI region.</summary>
	/// <param name="hrgn">The HRGN.</param>
	/// <returns>The region.</returns>
	/// <exception cref="ArgumentException"><paramref name="hrgn"/> is not a region.</exception>
	internal static Region FromHrgn(IntPtr hrgn)
	{
		uint size = GetRegionData(hrgn, 0, null);
		if (size < 32)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(hrgn));
		}

		byte[] data = new byte[size];
		fixed (byte* p = data)
		{
			if (GetRegionData(hrgn, size, p) == 0)
			{
				throw new ArgumentException("Parameter is not valid.", nameof(hrgn));
			}

			int count = ((int*)p)[2];
			int* rects = (int*)(p + ((int*)p)[0]);
			Region region = new();
			region.MakeEmpty();
			for (int i = 0; i < count && 32 + ((i + 1) * 16) <= data.Length; i++)
			{
				int* r = rects + (i * 4);
				region.Union(Rectangle.FromLTRB(r[0], r[1], r[2], r[3]));
			}

			return region;
		}
	}

	/// <summary>Frees a GDI object (bitmap, region, font).</summary>
	/// <param name="handle">The handle.</param>
	internal static void Free(IntPtr handle) => DeleteObject(handle);

	/// <summary>Creates a GDI font of a <see cref="LOGFONT"/>.</summary>
	/// <param name="logFont">The <see cref="LOGFONT"/>.</param>
	/// <returns>The HFONT.</returns>
	internal static IntPtr ToHfont(in LOGFONT logFont)
	{
		fixed (LOGFONT* lf = &logFont)
		{
			IntPtr hfont = CreateFontIndirectW(lf);
			return hfont != IntPtr.Zero ? hfont : throw new ArgumentException("Parameter is not valid.");
		}
	}

	/// <summary>Reads the <see cref="LOGFONT"/> of a GDI font.</summary>
	/// <param name="hfont">The HFONT.</param>
	/// <returns>The <see cref="LOGFONT"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="hfont"/> is not a font.</exception>
	internal static LOGFONT ReadLogFont(IntPtr hfont)
	{
		LOGFONT lf = default;
		if (hfont == IntPtr.Zero || GetObjectW(hfont, sizeof(LOGFONT), &lf) != sizeof(LOGFONT))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(hfont));
		}

		return lf;
	}

	/// <summary>Reads the <see cref="LOGFONT"/> of the font selected into a device context.</summary>
	/// <param name="hdc">The device context.</param>
	/// <returns>The <see cref="LOGFONT"/>.</returns>
	internal static LOGFONT ReadLogFontOfDeviceContext(IntPtr hdc)
	{
		IntPtr hfont = GetCurrentObject(hdc, ObjFont);
		return ReadLogFont(hfont);
	}

	/// <summary>Gets the size of the visible area of a device context (its clip box, from the origin) and its resolution.</summary>
	/// <param name="hdc">The device context.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="dpiX">The horizontal resolution.</param>
	/// <param name="dpiY">The vertical resolution.</param>
	internal static void GetDeviceContextBounds(IntPtr hdc, out int width, out int height, out float dpiX, out float dpiY)
	{
		Rect box;
		if (GetClipBox(hdc, &box) == 0)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(hdc));
		}

		width = Math.Max(1, box.Right);
		height = Math.Max(1, box.Bottom);
		int x = GetDeviceCaps(hdc, LogPixelsX), y = GetDeviceCaps(hdc, LogPixelsY);
		dpiX = x > 0 ? x : 96F;
		dpiY = y > 0 ? y : 96F;
	}

	/// <summary>Gets the device context of a window's client area.</summary>
	/// <param name="hwnd">The window.</param>
	/// <returns>The HDC; free it with <see cref="ReleaseWindowDC"/>.</returns>
	internal static IntPtr GetWindowDC(IntPtr hwnd)
	{
		IntPtr hdc = GetDC(hwnd);
		return hdc != IntPtr.Zero ? hdc : throw new Win32Exception(Marshal.GetLastWin32Error());
	}

	/// <summary>Releases the device context of a window.</summary>
	/// <param name="hwnd">The window.</param>
	/// <param name="hdc">The device context.</param>
	internal static void ReleaseWindowDC(IntPtr hwnd, IntPtr hdc) => ReleaseDC(hwnd, hdc);

	/// <summary>Copies a device context into a new bitmap (32 bits per pixel without alpha).</summary>
	/// <param name="hdc">The device context.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns>The bitmap.</returns>
	internal static Bitmap CopyFromDeviceContext(IntPtr hdc, int width, int height)
	{
		using DibSurface surface = new(width, height);
		if (!BitBlt(surface.Hdc, 0, 0, width, height, hdc, 0, 0, SrcCopy))
		{
			throw new Win32Exception(Marshal.GetLastWin32Error());
		}

		Bitmap bitmap = new(width, height, PixelFormat.Format32bppRgb);
		try
		{
			byte* bits = surface.Bits;
			for (long i = 3, n = (long)width * height * 4; i < n; i += 4)
			{
				bits[i] = 255;
			}

			WritePixels(bitmap, PixelFormat.Format32bppRgb, bits);
			return bitmap;
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}
	}

	/// <summary>Copies a bitmap to a device context at (x, y).</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="format">The format the pixels are read in: 32bpp RGB (alpha ignored) or premultiplied ARGB.</param>
	/// <param name="hdc">The device context.</param>
	/// <param name="x">The left in the device context.</param>
	/// <param name="y">The top in the device context.</param>
	/// <param name="width">The width copied.</param>
	/// <param name="height">The height copied.</param>
	internal static void CopyToDeviceContext(Bitmap bitmap, PixelFormat format, IntPtr hdc, int x, int y, int width, int height)
	{
		using DibSurface surface = new(width, height);
		ReadPixels(bitmap, format, surface.Bits, width, height);
		BitBlt(hdc, x, y, width, height, surface.Hdc, 0, 0, SrcCopy);
	}

	/// <summary>Copies from the screen to a device context with a raster operation.</summary>
	/// <param name="hdc">The target device context.</param>
	/// <param name="sourceX">The left on the screen.</param>
	/// <param name="sourceY">The top on the screen.</param>
	/// <param name="destinationX">The left in the target.</param>
	/// <param name="destinationY">The top in the target.</param>
	/// <param name="size">The size.</param>
	/// <param name="rop">The raster operation.</param>
	internal static void CopyFromScreen(IntPtr hdc, int sourceX, int sourceY, int destinationX, int destinationY, Size size, uint rop)
	{
		if (size.Width <= 0 || size.Height <= 0)
		{
			return;
		}

		IntPtr screen = GetDC(IntPtr.Zero);
		if (screen == IntPtr.Zero)
		{
			throw new Win32Exception(Marshal.GetLastWin32Error());
		}

		try
		{
			// As System.Drawing.Common: the result of BitBlt is not checked (nothing is copied where it fails).
			BitBlt(hdc, destinationX, destinationY, size.Width, size.Height, screen, sourceX, sourceY, rop);
		}
		finally
		{
			ReleaseDC(IntPtr.Zero, screen);
		}
	}

	/// <summary>
	/// Reads a rectangle of the screen (pixels of the virtual screen) into opaque 32 bits-per-pixel ARGB values, row by
	/// row: GDI's <c>BitBlt</c> from the screen's device context, which gives black where no monitor is.
	/// </summary>
	/// <param name="source">The rectangle, not empty.</param>
	/// <param name="pixels">The pixels, <c>source.Width * source.Height</c>.</param>
	internal static void CaptureScreen(Rectangle source, Span<uint> pixels)
	{
		using DibSurface surface = new(source.Width, source.Height);
		CopyFromScreen(surface.Hdc, source.X, source.Y, 0, 0, source.Size, SrcCopy);
		var bits = new ReadOnlySpan<uint>(surface.Bits, source.Width * source.Height);
		for (int i = 0; i < bits.Length; i++)
		{
			pixels[i] = bits[i] | 0xFF000000;
		}
	}

	/// <summary>Reads the pixels of a bitmap in a 32 bits-per-pixel format into rows without padding.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="format">The format.</param>
	/// <param name="target">The rows.</param>
	/// <param name="width">The width read (at most the bitmap's), or -1 for the whole width.</param>
	/// <param name="height">The height read (at most the bitmap's), or -1 for the whole height.</param>
	internal static void ReadPixels(Bitmap bitmap, PixelFormat format, byte* target, int width = -1, int height = -1)
	{
		int w = Math.Min(width < 0 ? bitmap.Width : width, bitmap.Width);
		int h = Math.Min(height < 0 ? bitmap.Height : height, bitmap.Height);
		int targetStride = (width < 0 ? bitmap.Width : width) * 4;
		if (w <= 0 || h <= 0)
		{
			return;
		}

		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, format);
		try
		{
			for (int y = 0; y < h; y++)
			{
				Buffer.MemoryCopy((byte*)data.Scan0 + ((long)y * data.Stride), target + ((long)y * targetStride), w * 4, w * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	/// <summary>Writes rows without padding of a 32 bits-per-pixel format into a bitmap of the same size.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="format">The format.</param>
	/// <param name="source">The rows.</param>
	internal static void WritePixels(Bitmap bitmap, PixelFormat format, byte* source)
	{
		int width = bitmap.Width, height = bitmap.Height;
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, format);
		try
		{
			for (int y = 0; y < height; y++)
			{
				Buffer.MemoryCopy(source + ((long)y * width * 4), (byte*)data.Scan0 + ((long)y * data.Stride), width * 4, width * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	/// <summary>Creates a top-down 32 bits-per-pixel DIB section.</summary>
	private static IntPtr CreateDib(int width, int height, out byte* bits)
	{
		BitmapInfoHeader header = new()
		{
			Size = sizeof(BitmapInfoHeader),
			Width = width,
			Height = -height,
			Planes = 1,
			BitCount = 32,
		};
		void* pointer;
		IntPtr hbitmap = CreateDIBSection(IntPtr.Zero, &header, DibRgbColors, &pointer, IntPtr.Zero, 0);
		if (hbitmap == IntPtr.Zero || pointer == null)
		{
			throw new Win32Exception(Marshal.GetLastWin32Error(), "The bitmap is too large for GDI.");
		}

		bits = (byte*)pointer;
		return hbitmap;
	}

	private static bool TryGetBitmapSize(IntPtr hbitmap, out int width, out int height, out int depth)
	{
		BitmapObject info;
		if (hbitmap == IntPtr.Zero || GetObjectW(hbitmap, sizeof(BitmapObject), &info) == 0)
		{
			width = height = depth = 0;
			return false;
		}

		width = info.Width;
		height = Math.Abs(info.Height);
		depth = info.BitsPixel;
		return width > 0 && height > 0;
	}

	/// <summary>Reads a GDI bitmap as top-down 32 bits-per-pixel rows (B, G, R, A).</summary>
	private static byte[] ReadBits(IntPtr hbitmap, int width, int height, IntPtr hpalette)
	{
		byte[] pixels = new byte[(long)width * height * 4];
		IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
		if (dc == IntPtr.Zero)
		{
			throw new Win32Exception(Marshal.GetLastWin32Error());
		}

		IntPtr oldPalette = IntPtr.Zero;
		try
		{
			if (hpalette != IntPtr.Zero)
			{
				oldPalette = SelectPalette(dc, hpalette, false);
				RealizePalette(dc);
			}

			// The header and room for a color table GetDIBits may write.
			byte* info = stackalloc byte[sizeof(BitmapInfoHeader) + (256 * 4)];
			*(BitmapInfoHeader*)info = new BitmapInfoHeader
			{
				Size = sizeof(BitmapInfoHeader),
				Width = width,
				Height = -height,
				Planes = 1,
				BitCount = 32,
			};
			fixed (byte* p = pixels)
			{
				if (GetDIBits(dc, hbitmap, 0, (uint)height, p, info, DibRgbColors) == 0)
				{
					throw new ArgumentException("Parameter is not valid.", nameof(hbitmap));
				}
			}

			return pixels;
		}
		finally
		{
			if (oldPalette != IntPtr.Zero)
			{
				SelectPalette(dc, oldPalette, false);
			}

			DeleteDC(dc);
		}
	}

	[DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool BitBlt(IntPtr hdc, int x, int y, int width, int height, IntPtr hdcSource, int sourceX, int sourceY, uint rop);

	[DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
	private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DeleteDC(IntPtr hdc);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern IntPtr SelectObject(IntPtr hdc, IntPtr gdiObject);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DeleteObject(IntPtr gdiObject);

	[DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
	private static extern IntPtr CreateDIBSection(IntPtr hdc, BitmapInfoHeader* info, uint usage, void** bits, IntPtr section, uint offset);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern int GetDIBits(IntPtr hdc, IntPtr hbitmap, uint start, uint lines, void* bits, void* info, uint usage);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern IntPtr CreateBitmap(int width, int height, uint planes, uint bitCount, void* bits);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern int GetObjectW(IntPtr gdiObject, int size, void* buffer);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern int GetDeviceCaps(IntPtr hdc, int index);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern int GetClipBox(IntPtr hdc, Rect* rect);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern IntPtr GetCurrentObject(IntPtr hdc, uint type);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern IntPtr CreateFontIndirectW(LOGFONT* logFont);

	[DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
	private static extern IntPtr ExtCreateRegion(IntPtr transform, uint count, void* data);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern uint GetRegionData(IntPtr hrgn, uint count, void* data);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern IntPtr CreatePalette(void* logPalette);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern IntPtr SelectPalette(IntPtr hdc, IntPtr hpalette, [MarshalAs(UnmanagedType.Bool)] bool forceBackground);

	[DllImport("gdi32.dll", ExactSpelling = true)]
	private static extern uint RealizePalette(IntPtr hdc);

	[DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
	private static extern IntPtr GetDC(IntPtr hwnd);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

	[DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
	private static extern IntPtr CreateIconIndirect(IconInfo* info);

	[DllImport("user32.dll", ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetIconInfo(IntPtr hicon, IconInfo* info);

	[DllImport("user32.dll", ExactSpelling = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DestroyIcon(IntPtr hicon);

	[DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
	private static extern IntPtr LoadImageW(IntPtr hinstance, string name, uint type, int width, int height, uint flags);

	[DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
	private static extern IntPtr ExtractAssociatedIconW(IntPtr hinstance, char* path, ushort* index);

	[DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
	private static extern int SHDefExtractIconW(string file, int index, uint flags, IntPtr* large, IntPtr* small, uint size);

	[StructLayout(LayoutKind.Sequential)]
	private struct BitmapInfoHeader
	{
		public int Size;
		public int Width;
		public int Height;
		public ushort Planes;
		public ushort BitCount;
		public uint Compression;
		public uint SizeImage;
		public int XPelsPerMeter;
		public int YPelsPerMeter;
		public uint ClrUsed;
		public uint ClrImportant;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct BitmapObject
	{
		public int Type;
		public int Width;
		public int Height;
		public int WidthBytes;
		public ushort Planes;
		public ushort BitsPixel;
		public IntPtr Bits;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct IconInfo
	{
		public int IsIcon;
		public uint HotspotX;
		public uint HotspotY;
		public IntPtr Mask;
		public IntPtr Color;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct Rect
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	/// <summary>A top-down 32 bits-per-pixel DIB section selected into a memory device context.</summary>
	internal sealed class DibSurface : IDisposable
	{
		private readonly IntPtr bitmap;
		private readonly IntPtr previous;

		/// <summary>Initializes a new instance of the <see cref="DibSurface"/> class.</summary>
		/// <param name="width">The width.</param>
		/// <param name="height">The height.</param>
		public DibSurface(int width, int height)
		{
			this.Width = width;
			this.Height = height;
			this.bitmap = CreateDib(width, height, out byte* bits);
			this.Bits = bits;
			this.Hdc = CreateCompatibleDC(IntPtr.Zero);
			if (this.Hdc == IntPtr.Zero)
			{
				int error = Marshal.GetLastWin32Error();
				DeleteObject(this.bitmap);
				throw new Win32Exception(error);
			}

			this.previous = SelectObject(this.Hdc, this.bitmap);
		}

		/// <summary>Gets the memory device context.</summary>
		public IntPtr Hdc { get; }

		/// <summary>Gets the pixels: B, G, R, A bytes, top-down rows without padding.</summary>
		public byte* Bits { get; }

		/// <summary>Gets the width.</summary>
		public int Width { get; }

		/// <summary>Gets the height.</summary>
		public int Height { get; }

		/// <inheritdoc/>
		public void Dispose()
		{
			SelectObject(this.Hdc, this.previous);
			DeleteDC(this.Hdc);
			DeleteObject(this.bitmap);
		}
	}
}
