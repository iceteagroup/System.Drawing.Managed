// Copyright (c) Ice Tea Group LLC.

#if SDC_INTEROP
extern alias sdc;
#endif

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Ico;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Runtime.Versioning;
#if SDC_INTEROP
using Gdi = sdc::System.Drawing;
#endif

namespace System.Drawing;

/// <summary>
/// Represents a Windows icon, which is a small bitmap image that is used to represent an object. Icons can be thought
/// of as transparent bitmaps, although their size is determined by the system.
/// </summary>
/// <remarks>
/// <para>
/// An icon built from an ICO file keeps the whole file: <see cref="Save"/> writes every image (PNG images stay PNG),
/// and <see cref="Icon(Icon, Size)"/> picks another size from it. The image of the requested size is chosen by the
/// rule GDI+ follows (see <see cref="IcoDecoder.SelectBest"/>) and decoded once, when the icon is
/// created; an icon is immutable afterwards, so one icon can be drawn by several threads at once.
/// </para>
/// <para>
/// There is no HICON outside Windows: <see cref="Handle"/>, <see cref="FromHandle"/>, <see cref="Bitmap.GetHicon"/>
/// and <see cref="Bitmap.FromHicon"/> throw <see cref="PlatformNotSupportedException"/> there. On Windows they call
/// the Win32 icon functions (<c>CreateIconIndirect</c>, <c>GetIconInfo</c>).
/// </para>
/// </remarks>
[Serializable]
[TypeConverter(typeof(IconConverter))]
public sealed class Icon : MarshalByRefObject, ICloneable, IDisposable, ISerializable
{
	/// <summary>The default icon size, <c>SystemInformation.IconSize</c> at 96 DPI.</summary>
	internal const int DefaultSize = 32;

	/// <summary>The small icon size, <c>SystemInformation.SmallIconSize</c> at 96 DPI.</summary>
	internal const int SmallSize = 16;

	/// <summary>
	/// The colour <see cref="ToBitmap"/> gives the "inverted screen" pixels of a monochrome image: the value is consistent with GDI+ drawing the
	/// icon over the opaque key colour 0x0D0B0C, which it then makes transparent, and the inverted pixels become the
	/// complement of the key, opaque 0xF2F4F3 (corpus golden <c>icons/tobitmap-1bpp</c>).
	/// </summary>
	internal const uint MonochromeInverseArgb = 0xFFF2F4F3;

	/// <summary>The largest icon file read (bytes).</summary>
	private const long MaxFileBytes = 256L << 20;

	/// <summary>
	/// The limits applied to icon data: the icon ones, or the lower pixel count and decoded size an application
	/// configured for all images (<see cref="CodecLimits.Default"/>).
	/// </summary>
	private static readonly CodecLimits Limits = CreateLimits(CodecLimits.Default);

	/// <summary>Returns the limits for icon data under the limits configured for all images.</summary>
	/// <param name="configured">The default limits of the decoders.</param>
	/// <returns>The icon limits, lowered to the pixel count and the decoded size of <paramref name="configured"/> when those are lower.</returns>
	internal static CodecLimits CreateLimits(CodecLimits configured) => new()
	{
		MaxDimension = 4096,
		MaxPixels = Math.Min(1L << 24, configured.MaxPixels),
		MaxFrames = 1024,
		MaxTotalBytes = Math.Min(1L << 28, configured.MaxTotalBytes),
	};

	/// <summary>The ICO file this icon was created from (every image), or <see langword="null"/> for an icon with one image.</summary>
	private readonly byte[]? iconData;

	/// <summary>The chosen image (Format32bppArgb), never handed out: drawn directly, copied by <see cref="ToBitmap"/>.</summary>
	private readonly Bitmap image;

	// backing field for the GdiIcon property (a System.Drawing.Common Icon), typed IDisposable so that using and disposing
	// a Icon never loads System.Drawing.Common, which applications without Windows Forms or WPF do not have.
	private IDisposable? gdiIcon;

	// The icon handle of Handle (Windows), created on first use and destroyed with the icon.
	private IntPtr handle;
	private bool isDisposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class from the specified file name.
	/// </summary>
	/// <param name="fileName">The file to load the <see cref="Icon"/> from.</param>
	public Icon(string fileName)
		: this(fileName, 0, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class of the specified size from the specified file.
	/// </summary>
	/// <param name="fileName">The name and path to the file that contains the icon data.</param>
	/// <param name="size">The desired size of the icon.</param>
	/// <exception cref="ArgumentException">The file does not contain icon data.</exception>
	public Icon(string fileName, Size size)
		: this(fileName, size.Width, size.Height)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class with the specified width and height from the
	/// specified file. When the file has no image of that size, the closest one is used.
	/// </summary>
	/// <param name="fileName">The name and path to the file that contains the icon data.</param>
	/// <param name="width">The desired width of the <see cref="Icon"/>.</param>
	/// <param name="height">The desired height of the <see cref="Icon"/>.</param>
	/// <exception cref="ArgumentException">The file does not contain icon data.</exception>
	public Icon(string fileName, int width, int height)
		: this(ReadFile(fileName), width, height)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class and attempts to find a version of the icon that
	/// matches the requested size. An icon with a single image is duplicated.
	/// </summary>
	/// <param name="original">The <see cref="Icon"/> from which to load the newly sized icon.</param>
	/// <param name="size">The size of the new icon.</param>
	/// <exception cref="ArgumentException"><paramref name="original"/> is <see langword="null"/>.</exception>
	public Icon(Icon original, Size size)
		: this(original, size.Width, size.Height)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class and attempts to find a version of the icon that
	/// matches the requested size. An icon with a single image is duplicated.
	/// </summary>
	/// <param name="original">The icon to load the different size from.</param>
	/// <param name="width">The width of the new icon.</param>
	/// <param name="height">The height of the new icon.</param>
	/// <exception cref="ArgumentException"><paramref name="original"/> is <see langword="null"/>.</exception>
	public Icon(Icon original, int width, int height)
	{
		if (original is null)
		{
			throw new ArgumentException("Value of 'null' is not valid for 'original'.", nameof(original));
		}

		original.ThrowIfDisposed();
		if (original.iconData is { } data)
		{
			this.iconData = data;
			this.image = Decode(data, width, height);
		}
		else
		{
			this.image = new Bitmap(original.image.Raster.Clone());
		}

		this.Size = new Size(this.image.Width, this.image.Height);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class from a resource in the specified assembly.
	/// </summary>
	/// <param name="type">A <see cref="Type"/> that specifies the assembly in which to look for the resource.</param>
	/// <param name="resource">The resource name to load.</param>
	/// <exception cref="ArgumentException">The resource cannot be found in the assembly of <paramref name="type"/>.</exception>
	public Icon(Type type, string resource)
		: this(ReadResource(type, resource), 0, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class from the specified data stream.
	/// </summary>
	/// <param name="stream">The data stream from which to load the <see cref="Icon"/>.</param>
	/// <exception cref="ArgumentException"><paramref name="stream"/> is <see langword="null"/> or not icon data.</exception>
	public Icon(Stream stream)
		: this(stream, 0, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class of the specified size from the specified stream.
	/// </summary>
	/// <param name="stream">The stream that contains the icon data.</param>
	/// <param name="size">The desired size of the icon.</param>
	/// <exception cref="ArgumentException"><paramref name="stream"/> is <see langword="null"/> or not icon data.</exception>
	public Icon(Stream stream, Size size)
		: this(stream, size.Width, size.Height)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class from the specified data stream and with the
	/// specified width and height.
	/// </summary>
	/// <param name="stream">The data stream from which to load the icon.</param>
	/// <param name="width">The width, in pixels, of the icon.</param>
	/// <param name="height">The height, in pixels, of the icon.</param>
	/// <exception cref="ArgumentException"><paramref name="stream"/> is <see langword="null"/> or not icon data.</exception>
	public Icon(Stream stream, int width, int height)
		: this(ReadStream(stream), width, height)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class from ICO data, which it keeps.
	/// </summary>
	/// <param name="data">The ICO file.</param>
	/// <param name="width">The requested width (0 for the default).</param>
	/// <param name="height">The requested height (0 for the default).</param>
	internal Icon(byte[] data, int width, int height)
	{
		this.image = Decode(data, width, height);
		this.iconData = data;
		this.Size = new Size(this.image.Width, this.image.Height);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Icon"/> class with a single image, which it owns.
	/// </summary>
	/// <param name="pixels">The image (any layout; kept as Format32bppArgb).</param>
	private Icon(PixelBuffer pixels)
	{
		if (pixels.Layout != PixelLayout.Format32bppArgb)
		{
			pixels = PixelOperations.ConvertTo(pixels, PixelLayout.Format32bppArgb);
		}

		pixels.DpiX = 96;
		pixels.DpiY = 96;
		this.image = new Bitmap(pixels);
		this.Size = new Size(pixels.Width, pixels.Height);
	}

	private Icon(SerializationInfo info, StreamingContext context)
	{
		byte[]? data = null;
		Size size = Size.Empty;
		SerializationInfoEnumerator enumerator = info.GetEnumerator();
		while (enumerator.MoveNext())
		{
			if (string.Equals(enumerator.Name, "IconData", StringComparison.OrdinalIgnoreCase))
			{
				data = enumerator.Value as byte[];
			}
			else if (string.Equals(enumerator.Name, "IconSize", StringComparison.OrdinalIgnoreCase) && enumerator.Value is Size s)
			{
				size = s;
			}
		}

		if (data is null)
		{
			throw new SerializationException("Missing icon data.");
		}

		this.image = Decode(data, size.Width, size.Height);
		this.iconData = data;
		this.Size = new Size(this.image.Width, this.image.Height);
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="Icon"/> class.
	/// </summary>
	~Icon() => this.Dispose(false);

	/// <summary>
	/// Gets the Windows handle for this <see cref="Icon"/>. This is not a copy of the handle; do not free it.
	/// </summary>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: there are no icon handles.</exception>
	[Browsable(false)]
	public IntPtr Handle
	{
		get
		{
			this.ThrowIfDisposed();
			if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
			{
				throw new PlatformNotSupportedException("Icon handles (HICON) exist only on Windows.");
			}

			return this.GetHandle();
		}
	}

	/// <summary>
	/// Gets the height of this <see cref="Icon"/>.
	/// </summary>
	[Browsable(false)]
	public int Height => this.Size.Height;

	/// <summary>
	/// Gets the size of this <see cref="Icon"/>: the size of the image chosen from the icon file.
	/// </summary>
	public Size Size { get; }

	/// <summary>
	/// Gets the width of this <see cref="Icon"/>.
	/// </summary>
	[Browsable(false)]
	public int Width => this.Size.Width;

	/// <summary>
	/// Gets a value indicating whether this is a shared icon (<see cref="SystemIcons"/>) that <see cref="Dispose()"/>
	/// leaves intact.
	/// </summary>
	internal bool IsShared { get; init; }

	/// <summary>Gets the chosen image, for drawing (read-only).</summary>
	internal Bitmap DrawingImage
	{
		get
		{
			this.ThrowIfDisposed();
			return this.image;
		}
	}

	/// <summary>Gets the ICO file the icon keeps, or <see langword="null"/>.</summary>
	internal byte[]? IconData => this.iconData;

#if SDC_INTEROP
	// GDI+ icon, used on Windows for the handle and the conversion operator.
	[SupportedOSPlatform("windows")]
	private Gdi.Icon GdiIcon
	{
		get
		{
			if (this.gdiIcon is null)
			{
				using MemoryStream stream = new(this.GetIconFile(), writable: false);
				Gdi.Icon created = new(stream, this.Size.Width, this.Size.Height);
				if (Interlocked.CompareExchange(ref this.gdiIcon, created, null) is not null)
				{
					created.Dispose();
				}
			}

			return (Gdi.Icon)this.gdiIcon!;
		}
	}

	/// <summary>
	/// Converts the specified <see cref="Gdi.Icon"/> to an <see cref="Icon"/>.
	/// </summary>
	/// <param name="icon">The icon to convert.</param>
	[SupportedOSPlatform("windows")]
	public static implicit operator Icon(Gdi.Icon icon)
	{
		Arguments.ThrowIfNull(icon);
		try
		{
			// an icon loaded from a file saves its file (every image).
			using MemoryStream stream = new();
			icon.Save(stream);
			return new Icon(stream.ToArray(), icon.Width, icon.Height);
		}
		catch (Exception e) when (e is ArgumentException or System.Runtime.InteropServices.ExternalException)
		{
			return FromGdiBitmap(icon);
		}
	}

	/// <summary>
	/// Converts the specified <see cref="Icon"/> to a <see cref="Gdi.Icon"/> (owned by <paramref name="icon"/>).
	/// </summary>
	/// <param name="icon">The icon to convert.</param>
	[SupportedOSPlatform("windows")]
	public static implicit operator Gdi.Icon(Icon icon)
	{
		Arguments.ThrowIfNull(icon);
		icon.ThrowIfDisposed();
		return icon.GdiIcon;
	}
#endif

	/// <summary>
	/// Returns an icon representation of an image that is contained in the specified file.
	/// </summary>
	/// <param name="filePath">The path to the file that contains an image.</param>
	/// <returns>
	/// The <see cref="Icon"/> representation of the image that is contained in the specified file. Outside Windows:
	/// the first icon of a PE file (.exe, .dll), the icon of an ICO file, the default application icon for a PE
	/// file without icons, and the default document icon for any other file.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="filePath"/> is empty or a UNC path.</exception>
	/// <exception cref="FileNotFoundException">The file does not exist.</exception>
	public static Icon? ExtractAssociatedIcon(string filePath)
	{
		Arguments.ThrowIfNull(filePath);
		if (filePath.Length == 0)
		{
			throw new ArgumentException("Value of '' is not valid for 'filePath'.", nameof(filePath));
		}

		// GDI+ parity: unverified (the UNC check of System.Drawing.Common).
		if (Uri.TryCreate(filePath, UriKind.Absolute, out Uri? uri) && uri.IsUnc)
		{
			throw new ArgumentException($"Value of '{filePath}' is not valid for 'filePath'.", nameof(filePath));
		}

		filePath = Path.GetFullPath(filePath);
		if (!File.Exists(filePath))
		{
			throw new FileNotFoundException(filePath);
		}

		// The shell's icon on Windows; SDM's own lookup elsewhere.
		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			return FromIconBitmap(GdiHandles.ExtractAssociatedIcon(filePath));
		}

		byte[] data = ReadFileBytes(filePath);
		if (IcoDecoder.IsIco(data) || PeIconReader.IsPe(data))
		{
			Icon? icon = ExtractFromData(data, 0, DefaultSize);
			if (icon is not null)
			{
				return icon;
			}

			if (PeIconReader.IsPe(data))
			{
				return SystemIcons.CreateStockIcon(StockIconId.Application, DefaultSize);
			}
		}

		return SystemIcons.CreateStockIcon(StockIconId.DocumentNoAssociation, DefaultSize);
	}

	/// <summary>
	/// Extracts a specified icon from the given <paramref name="filePath"/>, at the system large or small icon size.
	/// </summary>
	/// <param name="filePath">Path to an icon or PE (.dll, .exe) file.</param>
	/// <param name="id">
	/// Positive numbers refer to an icon index in the given file. Negative numbers refer to a specific native resource
	/// identifier in a PE (.dll, .exe) file.
	/// </param>
	/// <param name="smallIcon"><see langword="true"/> for the small icon size (16), <see langword="false"/> for the large one (32).</param>
	/// <returns>An <see cref="Icon"/>, or <see langword="null"/> if an icon can't be found with the specified <paramref name="id"/>.</returns>
	public static Icon? ExtractIcon(string filePath, int id, bool smallIcon = false)
		=> ExtractIcon(filePath, id, smallIcon ? SmallSize : DefaultSize);

	/// <summary>
	/// Extracts a specified icon from the given <paramref name="filePath"/>, resampled to <paramref name="size"/> when
	/// the file has no image of that size. The icon keeps only that image.
	/// </summary>
	/// <param name="filePath">Path to an icon or PE (.dll, .exe) file.</param>
	/// <param name="id">
	/// Positive numbers refer to an icon index in the given file. Negative numbers refer to a specific native resource
	/// identifier in a PE (.dll, .exe) file.
	/// </param>
	/// <param name="size">The desired size.</param>
	/// <returns>An <see cref="Icon"/>, or <see langword="null"/> if an icon can't be found with the specified <paramref name="id"/>.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is negative or larger than <see cref="ushort.MaxValue"/>.</exception>
	/// <exception cref="IOException"><paramref name="filePath"/> could not be accessed.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	public static Icon? ExtractIcon(string filePath, int id, int size)
	{
		Arguments.ThrowIfNull(filePath);
		Arguments.ThrowIfNegative(size);
		Arguments.ThrowIfGreaterThan(size, ushort.MaxValue);

		// GDI+ parity: unverified (size 0: the shell's default size is assumed).
		if (size == 0)
		{
			size = DefaultSize;
		}

#if NET
		if (OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			return FromIconBitmap(GdiHandles.ExtractIcon(filePath, id, size));
		}
#endif

		return ExtractFromData(ReadFileBytes(Path.GetFullPath(filePath)), id, size);
	}

	/// <summary>
	/// Creates a GDI+ <see cref="Icon"/> from the specified Windows handle to an icon (HICON).
	/// </summary>
	/// <param name="handle">A Windows handle to an icon.</param>
	/// <returns>The <see cref="Icon"/> this method creates (a copy of the icon's image).</returns>
	/// <exception cref="PlatformNotSupportedException">Not on Windows: there are no icon handles.</exception>
	public static Icon FromHandle(IntPtr handle)
	{
		if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			throw new PlatformNotSupportedException("Icon handles (HICON) exist only on Windows.");
		}

		if (handle == IntPtr.Zero)
		{
			throw new ArgumentException("Value of '0' is not valid for 'handle'.", nameof(handle));
		}

		return FromIconBitmap(GdiHandles.FromHicon(handle))!;
	}

	/// <summary>Makes an icon of the image of an icon handle, and disposes the image.</summary>
	private static Icon? FromIconBitmap(Bitmap? bitmap)
	{
		if (bitmap is null)
		{
			return null;
		}

		using (bitmap)
		{
			return FromPixels(PixelOperations.ConvertTo(bitmap.Raster, PixelLayout.Format32bppArgb));
		}
	}

	/// <summary>Gets the icon handle of this icon, created from its image on first use.</summary>
	[SupportedOSPlatform("windows6.1")]
	private IntPtr GetHandle()
	{
		if (this.handle == IntPtr.Zero)
		{
			IntPtr created;
			lock (this.image)
			{
				created = GdiHandles.ToHicon(this.image);
			}

			if (Interlocked.CompareExchange(ref this.handle, created, IntPtr.Zero) != IntPtr.Zero)
			{
				GdiHandles.FreeIcon(created);
			}
		}

		return this.handle;
	}

	/// <summary>
	/// Clones the <see cref="Icon"/>, creating a duplicate image.
	/// </summary>
	/// <returns>An object that can be cast to an <see cref="Icon"/>.</returns>
	public object Clone()
	{
		this.ThrowIfDisposed();
		return new Icon(this, this.Size.Width, this.Size.Height);
	}

	/// <summary>
	/// Releases all resources used by this <see cref="Icon"/>.
	/// </summary>
	public void Dispose()
	{
		if (this.IsShared)
		{
			// the icons of SystemIcons are shared by every caller (System.Drawing.Common returns the same instance too).
			return;
		}

		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Saves this <see cref="Icon"/> to the specified output <see cref="Stream"/>: the original icon file with all its
	/// images, or an icon file with the single image of an icon created from one image.
	/// </summary>
	/// <param name="outputStream">The <see cref="Stream"/> to save to.</param>
	/// <exception cref="ArgumentNullException"><paramref name="outputStream"/> is <see langword="null"/>.</exception>
	public void Save(Stream outputStream)
	{
		Arguments.ThrowIfNull(outputStream);
		this.ThrowIfDisposed();
		outputStream.Write(this.GetIconFile());
	}

	/// <summary>
	/// Converts this <see cref="Icon"/> to a GDI+ <see cref="Bitmap"/> (Format32bppArgb, transparency kept).
	/// </summary>
	/// <returns>A <see cref="Bitmap"/> that represents the converted <see cref="Icon"/>.</returns>
	/// <remarks>
	/// Masked pixels are transparent black. A monochrome (1 bpp) image keeps its "inverted screen" pixels (AND mask
	/// and XOR bit both set) as opaque <see cref="MonochromeInverseArgb"/>: GDI+ parity verified by the corpus
	/// golden <c>icons/tobitmap-1bpp</c>.
	/// </remarks>
	public Bitmap ToBitmap()
	{
		this.ThrowIfDisposed();
		if (this.iconData is { } data)
		{
			try
			{
				IReadOnlyList<IcoEntry> entries = IcoDecoder.ReadDirectory(data, Limits, out _);
				IcoEntry entry = entries[IcoDecoder.SelectBest(entries, this.Size.Width, this.Size.Height)];
				if (entry.BitCount == 1 && !entry.IsPng)
				{
					PixelBuffer pixels = IcoDecoder.DecodeEntry(data, entry, Limits, MonochromeInverseArgb);
					pixels.DpiX = 96;
					pixels.DpiY = 96;
					return new Bitmap(pixels);
				}
			}
			catch (Exception e) when (e is InvalidDataException or NotSupportedException or EndOfStreamException or OverflowException or ArgumentException or IndexOutOfRangeException)
			{
				// decoded once already when the icon was created: fall back to that image.
			}
		}

		return new Bitmap(this.image.Raster.Clone());
	}

	/// <summary>
	/// Gets a human-readable string that describes the <see cref="Icon"/>.
	/// </summary>
	/// <returns>A string that describes the <see cref="Icon"/>.</returns>
	public override string ToString() => "(Icon)";

	/// <summary>
	/// Populates a <see cref="SerializationInfo"/> with the data needed to serialize the target object.
	/// </summary>
	/// <param name="info">The <see cref="SerializationInfo"/> to populate with data.</param>
	/// <param name="context">The destination (see <see cref="StreamingContext"/>) for this serialization.</param>
	void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
	{
		this.ThrowIfDisposed();
		info.AddValue("IconData", this.GetIconFile(), typeof(byte[]));
		info.AddValue("IconSize", this.Size, typeof(Size));
	}

	/// <summary>
	/// Creates an icon with a single image from pixels, which it owns.
	/// </summary>
	/// <param name="pixels">The image.</param>
	/// <returns>The icon.</returns>
	internal static Icon FromPixels(PixelBuffer pixels) => new(pixels);

	/// <summary>
	/// Resamples an image to a square of <paramref name="size"/> pixels with high-quality bicubic filtering (edges
	/// extended, not faded).
	/// </summary>
	/// <param name="source">The image.</param>
	/// <param name="size">The width and height.</param>
	/// <returns>A new Format32bppArgb image.</returns>
	internal static PixelBuffer Resample(Bitmap source, int size)
	{
		using Bitmap target = new(size, size, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.CompositingMode = CompositingMode.SourceCopy;
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.PixelOffsetMode = PixelOffsetMode.HighQuality;
			using ImageAttributes attributes = new();
			attributes.SetWrapMode(WrapMode.TileFlipXY);
			g.DrawImage(source, new Rectangle(0, 0, size, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
		}

		return target.Raster.Clone();
	}

	/// <summary>Draws a size of an icon file as a single-image icon, resampled when the file lacks that size.</summary>
	/// <param name="data">The ICO file.</param>
	/// <param name="size">The width and height.</param>
	/// <returns>The icon.</returns>
	internal static Icon SingleImage(byte[] data, int size)
	{
		using Bitmap chosen = Decode(data, size, size);
		return FromPixels(chosen.Width == size && chosen.Height == size ? chosen.Raster.Clone() : Resample(chosen, size));
	}

	/// <summary>Returns the ICO file of this icon.</summary>
	/// <returns>The kept file, or a file encoding the single image.</returns>
	internal byte[] GetIconFile()
		=> this.iconData ?? IcoEncoder.Encode(new IcoImage[] { new(this.image.Raster) });

	/// <summary>Extracts an icon from the bytes of an ICO or PE file (managed reader for non-Windows systems).</summary>
	/// <param name="data">The file.</param>
	/// <param name="id">The index (zero or positive) or the negated resource id.</param>
	/// <param name="size">The width and height of the result.</param>
	/// <returns>The icon, or <see langword="null"/> when the file has no such icon.</returns>
	internal static Icon? ExtractFromData(byte[] data, int id, int size)
	{
		byte[]? ico = null;
		try
		{
			if (IcoDecoder.IsIco(data))
			{
				ico = id == 0 ? data : null;
			}
			else if (PeIconReader.IsPe(data))
			{
				ico = PeIconReader.ExtractIconGroup(data, id);
			}

			return ico is null ? null : SingleImage(ico, size);
		}
		catch (Exception e) when (e is InvalidDataException or ArgumentException or OverflowException)
		{
			// a malformed file has no icon the shell could show.
			return null;
		}
	}

	/// <summary>
	/// Chooses and decodes the image of an icon file for a requested size.
	/// </summary>
	/// <param name="data">The ICO file.</param>
	/// <param name="width">The requested width; 0 (or less) for the system icon size.</param>
	/// <param name="height">The requested height; 0 (or less) for the system icon size.</param>
	/// <returns>The image (Format32bppArgb).</returns>
	/// <exception cref="ArgumentException">The data is not a valid icon.</exception>
	private static Bitmap Decode(byte[] data, int width, int height)
	{
		// GDI+ parity: unverified (the documentation of Icon(Stream) says "the smallest image"; the Windows loader and
		// System.Drawing.Common use SystemInformation.IconSize, 32 x 32 at 96 DPI, when no size is given).
		width = width <= 0 ? DefaultSize : width;
		height = height <= 0 ? DefaultSize : height;

		// ICONDIR: idReserved 0, idType 1 (icon), idCount > 0. GDI+ parity: unverified (cursor files are refused).
		if (data.Length < 6 || data[0] != 0 || data[1] != 0 || data[2] != 1 || data[3] != 0 || (data[4] | data[5]) == 0)
		{
			throw InvalidIcon(null);
		}

		try
		{
			IReadOnlyList<IcoEntry> entries = IcoDecoder.ReadDirectory(data, Limits, out _);
			int best = IcoDecoder.SelectBest(entries, width, height);
			PixelBuffer pixels = IcoDecoder.DecodeEntry(data, entries[best], Limits);
			pixels.DpiX = 96;
			pixels.DpiY = 96;
			return new Bitmap(pixels);
		}
		catch (Exception e) when (e is InvalidDataException or NotSupportedException or EndOfStreamException or OverflowException or ArgumentException or IndexOutOfRangeException)
		{
			throw InvalidIcon(e);
		}
	}

	private static ArgumentException InvalidIcon(Exception? inner)
		=> new("Argument 'picture' must be a picture that can be used as a Icon.", inner);

	private static byte[] ReadStream(Stream stream)
	{
		if (stream is null)
		{
			throw new ArgumentException("Value of 'null' is not valid for 'stream'.", nameof(stream));
		}

		try
		{
			return CodecInput.ReadAll(stream, MaxFileBytes);
		}
		catch (InvalidDataException e)
		{
			throw InvalidIcon(e);
		}
	}

	private static byte[] ReadFile(string fileName)
	{
		Arguments.ThrowIfNull(fileName);
		using FileStream stream = new(fileName, FileMode.Open, FileAccess.Read, FileShare.Read);
		return ReadStream(stream);
	}

	private static byte[] ReadFileBytes(string filePath)
	{
		using FileStream stream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
		if (stream.Length > MaxFileBytes)
		{
			// larger than any icon resource file: read only what the PE headers can reference is not worth it.
			return Array.Empty<byte>();
		}

		return CodecInput.ReadAll(stream, MaxFileBytes);
	}

	private static byte[] ReadResource(Type type, string resource)
	{
		Arguments.ThrowIfNull(type);
		Arguments.ThrowIfNull(resource);
		using Stream stream = type.Module.Assembly.GetManifestResourceStream(type, resource)
			?? throw new ArgumentException($"Resource '{resource}' cannot be found in class '{type}'.");
		return ReadStream(stream);
	}

#if SDC_INTEROP
	[SupportedOSPlatform("windows")]
	private static Icon FromGdiBitmap(Gdi.Icon icon)
	{
		using Gdi.Bitmap bitmap = icon.ToBitmap();
		using Image converted = bitmap;
		return FromPixels(PixelOperations.ConvertTo(converted.Raster, PixelLayout.Format32bppArgb));
	}
#endif

	private void Dispose(bool disposing)
	{
		if (this.isDisposed)
		{
			return;
		}

		this.isDisposed = true;
		IntPtr hicon = Interlocked.Exchange(ref this.handle, IntPtr.Zero);
		if (hicon != IntPtr.Zero && OperatingSystem.IsWindowsVersionAtLeast(6, 1))
		{
			GdiHandles.FreeIcon(hicon);
		}

		if (disposing)
		{
			this.image.Dispose();
			if (OperatingSystem.IsWindowsVersionAtLeast(6, 1))
			{
				Interlocked.Exchange(ref this.gdiIcon, null)?.Dispose();
			}
		}
	}

	private void ThrowIfDisposed() => Arguments.ThrowIfDisposed(this.isDisposed, this);
}
