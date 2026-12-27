// Copyright (c) Ice Tea Group LLC.

#if SDC_INTEROP
extern alias sdc;
#endif

using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Versioning;
#if SDC_INTEROP
using Gdi = sdc::System.Drawing;
#endif

namespace System.Drawing;

/// <summary>
/// An abstract base class that provides functionality for the <see cref="Bitmap"/> class.
/// </summary>
/// <remarks>
/// The pixels live in an engine <see cref="PixelBuffer"/> in the GDI+ memory layout of <see cref="PixelFormat"/>:
/// the single source of truth that <see cref="Graphics"/> draws into, that <see cref="Bitmap.LockBits(Rectangle, ImageLockMode, PixelFormat)"/>
/// exposes without copying when the requested format matches, and that the codecs read and write.
/// An image loaded from a JPEG file keeps the file and decodes its pixels on first access; until then its size, pixel
/// format, resolution, flags and property items come from the headers, and a <see cref="Graphics.DrawImage(Image, Rectangle)"/>
/// that reduces it at least 8 times with a high-quality filter decodes it at 1/2, 1/4 or 1/8 scale instead
/// (<see cref="DeferredJpeg"/>).
/// </remarks>
[Serializable]
[TypeConverter(typeof(ImageConverter))]
public partial class Image : MarshalByRefObject, IDisposable, ICloneable, ISerializable
{
	/// <summary>ImageFlagsColorSpaceRGB | ImageFlagsHasRealPixelSize | ImageFlagsReadOnly: the flags of every decoded image.</summary>
	private const ImageFlags DecodedFlags = ImageFlags.ColorSpaceRgb | ImageFlags.HasRealPixelSize | ImageFlags.ReadOnly;

	/// <summary>The largest embedded EXIF thumbnail <see cref="GetThumbnailImage"/> decodes (1 megapixel).</summary>
	private const long MaxEmbeddedThumbnailPixels = 1L << 20;

	/// <summary>The decoder limits of an embedded thumbnail.</summary>
	private static readonly CodecLimits EmbeddedThumbnailLimits = new() { MaxPixels = MaxEmbeddedThumbnailPixels, MaxDimension = 8192, MaxTotalBytes = MaxEmbeddedThumbnailPixels * 4 };

	private readonly object syncLock = new();

	private PixelBuffer? raster;
	private DeferredJpeg? deferred;
	private ReducedRaster? reduced;
	private ImageFrameProvider? frames;
	private int activeFrameIndex;
	private Guid rawFormat = RawFormats.MemoryBmp;
	private List<PropertyEntry> properties = new();
	private byte[]? embeddedThumbnail;
	private bool pixelsWritten;
	private bool decoded;
	private bool hasRealDpi;
	private bool opaqueFile;
	private bool lossless;
	private int graphicsCount;
	private bool isDisposed;
	private MultiFrameSaveSession? saveSession;

	// backing field for the GdiImage property (a System.Drawing.Common Image), typed IDisposable so that using and disposing
	// a Image never loads System.Drawing.Common, which applications without Windows Forms or WPF do not have.
	private IDisposable? gdipImage;

	/// <summary>
	/// Initializes a new instance of the <see cref="Image"/> class over a pixel buffer, which it owns.
	/// </summary>
	/// <param name="raster">The pixels.</param>
	private protected Image(PixelBuffer raster)
		=> this.raster = raster;

	/// <summary>
	/// Initializes a new instance of the <see cref="Image"/> class from a decoded file.
	/// </summary>
	/// <param name="data">The decoded file.</param>
	private protected Image(DecodedImageData data)
	{
		this.InitializeFrom(data);
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Image"/> class without pixels. The derived class creates them on
	/// demand in <see cref="CreateRaster"/> (a metafile rasterizes itself when its pixels are needed).
	/// </summary>
	private protected Image()
	{
	}

#if SDC_INTEROP
	[SupportedOSPlatform("windows")]
	private Image(Gdi.Image image)
	{
		this.gdipImage = image;

		// An image created in memory has the raw format MemoryBmp, for which GDI+ has no encoder: save it as PNG (as
		// GDI+'s own Image.Save(Stream) does). Formats with a GDI+ encoder are kept, so JPEG/GIF/TIFF stay as they are.
		using MemoryStream mem = new();
		Gdi.Imaging.ImageFormat format = HasGdiEncoder(image.RawFormat) ? image.RawFormat : Gdi.Imaging.ImageFormat.Png;
		image.Save(mem, format);
		this.InitializeFrom(ImageCodecs.Decode(mem.ToArray()));
	}
#endif

	internal Image(SerializationInfo info, StreamingContext context)
	{
		SerializationInfoEnumerator enumerator = info.GetEnumerator();
		while (enumerator?.MoveNext() == true)
		{
			if (!string.Equals(enumerator.Name, "Data", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			if (enumerator.Value is not byte[] array)
			{
				continue;
			}

			this.InitializeFrom(DecodeBitmapData(array, false));
			return;
		}

		throw new SerializationException("Missing image data.");
	}

	/// <summary>
	/// Finalizes an instance of the <see cref="Image"/> class.
	/// </summary>
	~Image() => this.Dispose(false);

	/// <summary>
	/// Provides a callback method for determining when the <see cref="GetThumbnailImage"/> method should prematurely
	/// cancel execution.
	/// </summary>
	/// <returns><see langword="true"/> to cancel; otherwise, <see langword="false"/>.</returns>
	public delegate bool GetThumbnailImageAbort();

	/// <summary>
	/// Gets the width of this <see cref="Image"/>.
	/// </summary>
	[DefaultValue(false)]
	[Browsable(false)]
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public int Width => this.WidthCore;

	/// <summary>
	/// Gets the height of this <see cref="Image"/>.
	/// </summary>
	[DefaultValue(false)]
	[Browsable(false)]
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public int Height => this.HeightCore;

	/// <summary>
	/// Gets the width and height of this <see cref="Image"/>.
	/// </summary>
	public Size Size => new(this.Width, this.Height);

	/// <summary>
	/// Gets the width and height of this <see cref="Image"/>.
	/// </summary>
	/// <remarks>
	/// If the image is a bitmap, the width and height are returned in pixels. If the image is a metafile, the width
	/// and height are returned in 0.01 millimeter units.
	/// </remarks>
	public SizeF PhysicalDimension => this.PhysicalDimensionCore;

	/// <summary>
	/// Gets the horizontal resolution, in pixels-per-inch, of this <see cref="Image"/>.
	/// </summary>
	public float HorizontalResolution => this.HorizontalResolutionCore;

	/// <summary>
	/// Gets the vertical resolution, in pixels-per-inch, of this <see cref="Image"/>.
	/// </summary>
	public float VerticalResolution => this.VerticalResolutionCore;

	/// <summary>
	/// Gets the format of this <see cref="Image"/>.
	/// </summary>
	public ImageFormat RawFormat => this.RawFormatCore;

	/// <summary>
	/// Gets the pixel format for this <see cref="Image"/>.
	/// </summary>
	public PixelFormat PixelFormat => this.PixelFormatCore;

	/// <summary>
	/// Gets or sets the color palette used for this <see cref="Image"/>.
	/// </summary>
	/// <remarks>
	/// Like GDI+, the getter returns a copy: change the entries and assign the palette back to apply them. Images
	/// without a palette return an empty palette.
	/// </remarks>
	[Browsable(false)]
	public ColorPalette Palette
	{
		get
		{
			PixelBuffer buffer = this.CurrentRaster;
			if (buffer.Palette is not uint[] palette)
			{
				return new ColorPalette([], 0);
			}

			Color[] entries = new Color[palette.Length];
			for (int i = 0; i < palette.Length; i++)
			{
				entries[i] = Color.FromArgb(unchecked((int)palette[i]));
			}

			return new ColorPalette(entries, (int)buffer.PaletteFlags);
		}

		set
		{
			Arguments.ThrowIfNull(value);
			PixelBuffer buffer = this.CurrentRaster;
			this.pixelsWritten = true;
			if (buffer.Palette == null)
			{
				// GDI+ keeps no palette for formats that do not use one.
				return;
			}

			Color[] entries = value.Entries;
			int max = 1 << PixelLayoutInfo.BitsPerPixel(buffer.Layout);
			if (entries.Length == 0 || entries.Length > max)
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter, nameof(value));
			}

			uint[] palette = new uint[entries.Length];
			for (int i = 0; i < entries.Length; i++)
			{
				palette[i] = unchecked((uint)entries[i].ToArgb());
			}

			buffer.Palette = palette;
			buffer.PaletteFlags = (PaletteFlagsKind)value.Flags;
		}
	}

	/// <summary>
	/// Gets or sets an object that provides additional information about the image.
	/// </summary>
	public object? Tag { get; set; }

	/// <summary>
	/// Gets attribute flags for the pixel data of this <see cref="Image"/>.
	/// </summary>
	public int Flags => this.FlagsCore;

	/// <summary>
	///  Gets an array of GUIDs that represent the dimensions of frames within this <see cref="Image"/>.
	/// </summary>
	/// <remarks>
	/// A GIF always lists <see cref="FrameDimension.Time"/>, also when it holds a single image (GDI+ goldens: a GIF has
	/// no page dimension); other animations (PNG, WebP, JPEG XL) list it too; a multi-page TIFF lists
	/// <see cref="FrameDimension.Page"/>, and so do other images.
	/// </remarks>
	[Browsable(false)]
	public Guid[] FrameDimensionsList
	{
		get
		{
			this.ThrowIfDisposed();
			return [this.FrameDimension];
		}
	}

	/// <summary>
	/// Gets IDs of the property items stored in this <see cref="Image"/>.
	/// </summary>
	[Browsable(false)]
	public int[] PropertyIdList
	{
		get
		{
			this.ThrowIfDisposed();
			return this.properties.ConvertAll(p => p.Id).ToArray();
		}
	}

	/// <summary>
	/// Gets all the property items (pieces of metadata) stored in this <see cref="Image"/>.
	/// </summary>
	[Browsable(false)]
	public PropertyItem[] PropertyItems
	{
		get
		{
			this.ThrowIfDisposed();
			return this.properties.ConvertAll(ToPropertyItem).ToArray();
		}
	}

	/// <summary>
	/// Gets the index of the frame selected by <see cref="SelectActiveFrame(FrameDimension, int)"/>.
	/// </summary>
	internal int ActiveFrameIndex => this.activeFrameIndex;

	/// <summary>Gets a value indicating whether the image has been disposed.</summary>
	internal bool IsDisposed => this.isDisposed;

	/// <summary>Gets the number of frames of the image's frame dimension (1 for a single image).</summary>
	internal int FrameCount => this.FrameCountCore;

	/// <summary>Gets a value indicating whether the frames of the image are pages (a multi-page TIFF) rather than the frames of an animation.</summary>
	internal bool HasPageFrames => this.FrameCountCore > 1 && this.FrameDimension == Imaging.FrameDimension.Page.Guid;

	/// <summary>Gets the GUID of the image's only frame dimension (<see cref="FrameDimension.Time"/> for every GIF).</summary>
	private Guid FrameDimension
		=> this.frames?.Dimension ?? (this.rawFormat == RawFormats.Gif ? Imaging.FrameDimension.Time.Guid : Imaging.FrameDimension.Page.Guid);

	/// <summary>
	/// Gets the pixels of the active frame for reading: pending drawing is written to the buffer first. Disposed
	/// images throw <see cref="ArgumentException"/>, as GDI+ does.
	/// </summary>
	/// <exception cref="InvalidOperationException">The pixels are locked by <c>LockBits</c> (GDI+ WrongState): an
	/// operation that reads or replaces them cannot run before <c>UnlockBits</c>.</exception>
	internal PixelBuffer Raster
	{
		get
		{
			PixelBuffer buffer = this.CurrentRaster;
			ThrowIfLocked(buffer);
			return buffer;
		}
	}

	/// <summary>
	/// Gets the pixels of the active frame for writing: like <see cref="Raster"/>, and an open <see cref="Graphics"/>
	/// reloads them before it draws again.
	/// </summary>
	/// <exception cref="InvalidOperationException">The pixels are locked by <c>LockBits</c>.</exception>
	internal PixelBuffer WritableRaster
	{
		get
		{
			PixelBuffer buffer = this.Raster;
			this.pixelsWritten = true;
			return buffer;
		}
	}

	/// <summary>
	/// Gets the pixels of the active frame for <c>LockBits</c>: like <see cref="Raster"/> (<see cref="WritableRaster"/>
	/// for <paramref name="write"/>), but without the check of the lock, which <c>PixelLock.Lock</c> makes after it
	/// validated its other arguments, so that an invalid rectangle or format is reported before a bitmap that is
	/// already locked.
	/// </summary>
	/// <param name="write">Whether the lock can write the pixels.</param>
	/// <returns>The pixels.</returns>
	internal PixelBuffer RasterForLock(bool write)
	{
		PixelBuffer buffer = this.CurrentRaster;
		if (write)
		{
			this.pixelsWritten = true;
		}

		return buffer;
	}

	/// <summary>
	/// Gets the pixels of the active frame for an operation that only changes their metadata (resolution, palette),
	/// which GDI+ allows while the pixels are locked.
	/// </summary>
	internal PixelBuffer RasterForMetadata => this.CurrentRaster;

	/// <summary>Gets the property items as engine entries (for the encoders).</summary>
	internal IReadOnlyList<PropertyEntry> PropertyEntries => this.properties;

	/// <summary>Gets the width in pixels. A metafile, or a JPEG not decoded yet, reports it without decoding.</summary>
	private protected virtual int WidthCore => this.PendingHeader is { } header ? header.Width : this.CurrentRaster.Width;

	/// <summary>Gets the height in pixels. A metafile, or a JPEG not decoded yet, reports it without decoding.</summary>
	private protected virtual int HeightCore => this.PendingHeader is { } header ? header.Height : this.CurrentRaster.Height;

	/// <summary>Gets the physical dimension: pixels for a bitmap, 0.01 millimeter units for a metafile.</summary>
	private protected virtual SizeF PhysicalDimensionCore => new(this.Width, this.Height);

	/// <summary>Gets the horizontal resolution in pixels per inch.</summary>
	private protected virtual float HorizontalResolutionCore => this.PendingHeader is { } header ? header.DpiX : this.CurrentRaster.DpiX;

	/// <summary>Gets the vertical resolution in pixels per inch.</summary>
	private protected virtual float VerticalResolutionCore => this.PendingHeader is { } header ? header.DpiY : this.CurrentRaster.DpiY;

	/// <summary>Gets the file format of the image.</summary>
	private protected virtual ImageFormat RawFormatCore
	{
		get
		{
			this.ThrowIfDisposed();
			return KnownFormat(this.rawFormat);
		}
	}

	/// <summary>Gets the pixel format of the image.</summary>
	private protected virtual PixelFormat PixelFormatCore => (PixelFormat)(this.PendingHeader is { } header ? header.Layout : this.CurrentRaster.Layout);

	/// <summary>Gets the <see cref="ImageFlags"/> of the image.</summary>
	private protected virtual int FlagsCore
	{
		get
		{
			if (this.PendingHeader is { } header)
			{
				// A JPEG not decoded yet: 24bpp RGB, or 8bpp indexed with the opaque grey palette.
				return (int)(DecodedFlags | (this.hasRealDpi ? ImageFlags.HasRealDpi : ImageFlags.None));
			}

			PixelBuffer buffer = this.CurrentRaster;
			ImageFlags flags = ImageFlags.None;
			if (this.decoded)
			{
				// GDI+ goldens: ColorSpaceRgb | HasRealPixelSize | ReadOnly, HasRealDpi when the file stores a
				// resolution, HasAlpha for formats with alpha.
				flags = DecodedFlags;
				if (this.hasRealDpi)
				{
					flags |= ImageFlags.HasRealDpi;
				}

				if (!this.opaqueFile && (PixelLayoutInfo.HasAlpha(buffer.Layout) || HasTranslucentEntry(buffer.PaletteSpan)))
				{
					flags |= ImageFlags.HasAlpha;
				}
			}
			else if (PixelLayoutInfo.HasAlpha(buffer.Layout) || PixelLayoutInfo.IsIndexed(buffer.Layout))
			{
				// GDI+ goldens: bitmaps created in memory report HasAlpha for alpha and indexed formats only.
				flags = ImageFlags.HasAlpha;
			}

			return (int)flags;
		}
	}

	/// <summary>Gets the number of frames of the image.</summary>
	private protected virtual int FrameCountCore => this.frames?.Count ?? 1;

	/// <summary>Gets the active raster, creating it on demand, without writing pending drawing back.</summary>
	/// <remarks>
	/// Thread-safe: concurrent readers of an image whose pixels are created on demand (a metafile, a JPEG decoded on
	/// first use) create them once, under the image's lock, and all see the complete raster.
	/// </remarks>
	private PixelBuffer CurrentRaster
	{
		get
		{
			this.ThrowIfDisposed();
			PixelBuffer? current = Volatile.Read(ref this.raster);
			if (current == null)
			{
				lock (this.syncLock)
				{
					current = this.raster;
					if (current == null)
					{
						current = this.CreateRaster();
						Volatile.Write(ref this.raster, current);

						// The compressed file and a reduced decode are not needed any more (a draw that still samples
						// the reduced pixels keeps them alive). The file bytes go back to the pool once no clone shares
						// them (DeferredJpeg ownership).
						this.deferred?.Release();
						this.deferred = null;
						this.reduced = null;
					}
				}
			}

			return current;
		}
	}

	/// <summary>
	/// Gets the header of a JPEG whose pixels have not been decoded yet, or <see langword="null"/> when the image has
	/// its raster (or never had a deferred decode). Throws for a disposed image, as every other image property.
	/// </summary>
	private JpegHeader? PendingHeader
	{
		get
		{
			this.ThrowIfDisposed();
			return Volatile.Read(ref this.raster) == null ? Volatile.Read(ref this.deferred)?.Header : null;
		}
	}

#if SDC_INTEROP
	// GDI+ Image, used when required.
	[DebuggerHidden]
	[SupportedOSPlatform("windows")]
	private Gdi.Image GdiImage
	{
		get
		{
			if (this.gdipImage == null)
			{
				lock (this.syncLock)
				{
					if (this.gdipImage == null)
					{
						// GDI+ decodes BMP, PNG, JPEG, GIF, TIFF and ICO everywhere; other raw formats (SVG, WebP, a metafile
						// played to pixels) are handed over as PNG so the conversion never depends on optional codecs.
						MemoryStream mem = new();
						if (IsGdiPlusRawFormat(this.RawFormat))
						{
							this.Save(mem);
						}
						else
						{
							this.Save(mem, ImageFormat.Png);
						}

						mem.Position = 0;
						this.gdipImage = Gdi.Image.FromStream(mem);
					}
				}
			}

			return (Gdi.Image)this.gdipImage;
		}
	}

	[SupportedOSPlatform("windows")]
	private static bool HasGdiEncoder(Gdi.Imaging.ImageFormat format)
	{
		foreach (Gdi.Imaging.ImageCodecInfo codec in Gdi.Imaging.ImageCodecInfo.GetImageEncoders())
		{
			if (codec.FormatID == format.Guid)
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsGdiPlusRawFormat(ImageFormat format)
	{
		Guid g = format.Guid;
		return g == ImageFormat.Bmp.Guid || g == ImageFormat.Png.Guid || g == ImageFormat.Jpeg.Guid
			|| g == ImageFormat.Gif.Guid || g == ImageFormat.Tiff.Guid || g == ImageFormat.Icon.Guid;
	}

	/// <summary>
	/// Converts the specified <see cref='Gdi.Image'/> to a <see cref="Image"/>.
	/// </summary>
	/// <param name="image">The image to convert.</param>
	[SupportedOSPlatform("windows")]
	public static implicit operator Image(Gdi.Image image) => new(image);

	/// <summary>
	/// Converts the specified <see cref="Image"/> to a <see cref='Gdi.Image'/>.
	/// </summary>
	/// <param name="image">The image to convert.</param>
	[SupportedOSPlatform("windows")]
	public static implicit operator Gdi.Image(Image image) => image.GdiImage;
#endif

	/// <summary>
	/// Creates an <see cref="Image"/> from the specified file.
	/// </summary>
	/// <param name="filename">A string that contains the name of the file from which to create the <see cref="Image" />.</param>
	/// <returns>The <see cref="Image" /> this method creates.</returns>
	public static Image FromFile(string filename) => FromFile(filename, false);

	/// <summary>
	/// Creates an <see cref="Image" /> from the specified file using embedded color management information in that file.
	/// </summary>
	/// <param name="filename">A string that contains the name of the file from which to create the <see cref="Image" />.</param>
	/// <param name="useEmbeddedColorManagement"><c>true</c> to convert the colors to sRGB from the color management information embedded in the file (an ICC profile, the CICP colors of AVIF and HEIC, PNG gamma and chromaticities); otherwise, <see langword="false" /> (the colors load unchanged unless the <c>System.Drawing.Managed.UseEmbeddedColorManagement</c> switch is on).</param>
	/// <returns>The <see cref="Image" /> this method creates.</returns>
	/// <exception cref="FileNotFoundException">The file does not exist.</exception>
	/// <exception cref="OutOfMemoryException">The file is not a valid image (as GDI+ reports it;
	/// <see cref="ExternalException"/> on .NET 10 and later).</exception>
	public static Image FromFile(string filename, bool useEmbeddedColorManagement)
	{
		Arguments.ThrowIfNull(filename);
		filename = Path.GetFullPath(filename);
		if (!File.Exists(filename))
		{
			throw new FileNotFoundException(filename);
		}

		try
		{
			using FileStream file = new(filename, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1);
			return ReadForDecode(file, useEmbeddedColorManagement, out DecodedImageData? jpeg) is byte[] data ? FromData(data, useEmbeddedColorManagement) : new Bitmap(jpeg!);
		}
		catch (ArgumentException)
		{
			// GDI+ reports a file that is not a valid image with the status OutOfMemory.
			throw GdiPlusStatus.OutOfMemory();
		}
	}

	/// <summary>
	/// Creates an <see cref="Image" /> from the specified data stream.
	/// </summary>
	/// <param name="stream">A <see cref="Stream" /> that contains the data for this <see cref="Image" />.</param>
	/// <returns>The <see cref="Image" /> this method creates.</returns>
	public static Image FromStream(Stream stream)
		=> FromStream(stream, false);

	/// <summary>
	/// Creates an <see cref="Image"/> from the specified data stream.
	/// </summary>
	/// <param name="stream">A <see cref="Stream" /> that contains the data for this <see cref="Image" />.</param>
	/// <param name="useEmbeddedColorManagement"><c>true</c> to convert the colors to sRGB from the color management information embedded in the data stream (an ICC profile, the CICP colors of AVIF and HEIC, PNG gamma and chromaticities); otherwise, <see langword="false" /> (the colors load unchanged unless the <c>System.Drawing.Managed.UseEmbeddedColorManagement</c> switch is on).</param>
	/// <returns>The <see cref="Image"/> this method creates.</returns>
	public static Image FromStream(Stream stream, bool useEmbeddedColorManagement)
		=> FromStream(stream, useEmbeddedColorManagement, true);

	/// <summary>
	/// Creates an <see cref="Image"/> from the specified data stream, optionally using embedded color management
	/// information and validating the image data.
	/// </summary>
	/// <param name="stream">A <see cref="Stream" /> that contains the data for this <see cref="Image" />.</param>
	/// <param name="useEmbeddedColorManagement"><c>true</c> to convert the colors to sRGB from the color management information embedded in the data stream (an ICC profile, the CICP colors of AVIF and HEIC, PNG gamma and chromaticities); otherwise, <see langword="false" /> (the colors load unchanged unless the <c>System.Drawing.Managed.UseEmbeddedColorManagement</c> switch is on).</param>
	/// <param name="validateImageData"><c>true</c> to validate the image data; otherwise, <see langword="false" />. The data is always validated as a full decode would validate it (a JPEG file is checked at once and its pixels are decoded on first use).</param>
	/// <returns>The <see cref="Image"/> this method creates.</returns>
	/// <exception cref="ArgumentException">The stream does not contain a valid image.</exception>
	public static Image FromStream(Stream stream, bool useEmbeddedColorManagement, bool validateImageData)
	{
		Arguments.ThrowIfNull(stream);
		return ReadForDecode(stream, useEmbeddedColorManagement, out DecodedImageData? jpeg) is byte[] data ? FromData(data, useEmbeddedColorManagement) : new Bitmap(jpeg!);
	}

	/// <summary>
	/// Returns the color depth, in number of bits per pixel, of the specified pixel format.
	/// </summary>
	/// <param name="pixfmt">The <see cref="PixelFormat"/> member that specifies the format for which to find the size.</param>
	/// <returns>The color depth of the specified pixel format.</returns>
	public static int GetPixelFormatSize(PixelFormat pixfmt)
		=> (unchecked((int)pixfmt) >> 8) & 0xFF;

	/// <summary>
	/// Returns a value that indicates whether the pixel format for this <see cref="Image"/> contains alpha information.
	/// </summary>
	/// <param name="pixfmt">The <see cref="PixelFormat"/> to test.</param>
	/// <returns><c>true</c> if pixfmt contains alpha information; otherwise, <c>false</c>.</returns>
	public static bool IsAlphaPixelFormat(PixelFormat pixfmt)
		=> (pixfmt & PixelFormat.Alpha) != 0;

	/// <summary>
	/// Returns a value that indicates whether the pixel format is 64 bits per pixel.
	/// </summary>
	/// <param name="pixfmt">The <see cref="PixelFormat"/> to test.</param>
	/// <returns><c>true</c> if pixfmt is extended; otherwise, <c>false</c>.</returns>
	public static bool IsExtendedPixelFormat(PixelFormat pixfmt)
		=> (pixfmt & PixelFormat.Extended) != 0;

	/// <summary>
	/// Returns a value that indicates whether the pixel format is 32 bits per pixel.
	/// </summary>
	/// <param name="pixfmt">The <see cref="PixelFormat"/> to test.</param>
	/// <returns><c>true</c> if pixfmt is canonical; otherwise, <c>false</c>.</returns>
	public static bool IsCanonicalPixelFormat(PixelFormat pixfmt)
		=> (pixfmt & PixelFormat.Canonical) != 0;

	/// <summary>
	/// Creates a copy of this <see cref="Image"/>.
	/// </summary>
	/// <returns>The <see cref="Image"/> this method creates, cast as an object.</returns>
	public object Clone() => this.CloneCore();

	/// <summary>
	/// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
	/// </summary>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Gets the bounds of the image in the specified unit.
	/// </summary>
	/// <param name="pageUnit">Receives the unit of the bounds: <see cref="GraphicsUnit.Pixel"/> for a bitmap.</param>
	/// <returns>The bounds.</returns>
	public RectangleF GetBounds(ref GraphicsUnit pageUnit)
	{
		pageUnit = GraphicsUnit.Pixel;
		return new RectangleF(0, 0, this.Width, this.Height);
	}

	/// <summary>
	/// Returns information about the parameters supported by the specified image encoder.
	/// </summary>
	/// <param name="encoder">The class identifier of the encoder (<see cref="ImageCodecInfo.Clsid"/>).</param>
	/// <returns>The supported parameters, each with an example value; <see langword="null"/> for an unknown encoder.</returns>
	public EncoderParameters? GetEncoderParameterList(Guid encoder)
	{
		this.ThrowIfDisposed();
		ImageCodecInfo? codec = Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.Clsid == encoder);
		if (codec == null)
		{
			return null;
		}

		List<EncoderParameter> list = [];
		if (codec.FormatID == ImageFormat.Jpeg.Guid)
		{
			list.Add(new EncoderParameter(Imaging.Encoder.Transformation, new long[] { (long)EncoderValue.TransformRotate90, (long)EncoderValue.TransformRotate180, (long)EncoderValue.TransformRotate270, (long)EncoderValue.TransformFlipHorizontal, (long)EncoderValue.TransformFlipVertical }));
			list.Add(new EncoderParameter(Imaging.Encoder.Quality, 0L, 100L));
		}
		else if (codec.FormatID == ImageFormat.Tiff.Guid)
		{
			list.Add(new EncoderParameter(Imaging.Encoder.Compression, new long[] { (long)EncoderValue.CompressionLZW, (long)EncoderValue.CompressionNone }));
			list.Add(new EncoderParameter(Imaging.Encoder.SaveFlag, (long)EncoderValue.MultiFrame));
		}
		else if (codec.FormatID == ImageFormat.Gif.Guid)
		{
			// GDI+ golden codecs/gif-saveadd-*: ImageItems without values, then SaveFlag with one value.
			list.Add(new EncoderParameter(Imaging.Encoder.ImageItems, 0, EncoderParameterValueType.ValueTypePointer, IntPtr.Zero));
			list.Add(new EncoderParameter(Imaging.Encoder.SaveFlag, (long)EncoderValue.MultiFrame));
		}

		EncoderParameters result = new(list.Count);
		for (int i = 0; i < list.Count; i++)
		{
			result.Param[i] = list[i];
		}

		return result;
	}

	/// <summary>
	/// Returns the number of frames of the specified dimension.
	/// </summary>
	/// <param name="dimension">
	/// A <see cref="FrameDimension"/> that specifies the dimension to get the frame count for.
	/// </param>
	/// <returns>The number of frames of the specified dimension.</returns>
	/// <exception cref="ExternalException">The image does not have frames of this dimension (GDI+ goldens: <c>GetFrameCount(FrameDimension.Page)</c> of a GIF).</exception>
	/// <remarks>
	/// A bitmap created in memory has one frame of any dimension (GDI+ golden <c>codecs/gif-frame-dimension-errors</c>:
	/// <c>GetFrameCount(FrameDimension.Time)</c> of a new bitmap is 1, of a PNG file it throws).
	/// </remarks>
	public int GetFrameCount(FrameDimension dimension)
	{
		Arguments.ThrowIfNull(dimension);
		this.ThrowIfDisposed();
		if (dimension.Guid != this.FrameDimension && this.decoded)
		{
			throw new ExternalException("A generic error occurred in GDI+.");
		}

		return this.FrameCountCore;
	}

	/// <summary>
	/// Gets the specified property item from this <see cref="Image"/>.
	/// </summary>
	/// <param name="propid">The ID of the property item to get.</param>
	/// <returns>The <see cref="PropertyItem"/> this method gets.</returns>
	/// <exception cref="ArgumentException">The image has no such property item.</exception>
	public PropertyItem? GetPropertyItem(int propid)
	{
		this.ThrowIfDisposed();
		int index = this.properties.FindIndex(p => p.Id == propid);
		if (index < 0)
		{
			throw new ArgumentException("Property cannot be found.", nameof(propid));
		}

		return ToPropertyItem(this.properties[index]);
	}

	/// <summary>
	/// Removes the specified property item from this <see cref="Image"/>.
	/// </summary>
	/// <param name="propid">The ID of the property item to remove.</param>
	/// <exception cref="ArgumentException">The image has no such property item.</exception>
	public void RemovePropertyItem(int propid)
	{
		this.ThrowIfDisposed();
		if (this.properties.RemoveAll(p => p.Id == propid) == 0)
		{
			throw new ArgumentException("Property cannot be found.", nameof(propid));
		}
	}

	/// <summary>
	/// Stores the property item  (piece of metadata) in this <see cref="Image"/>.
	/// </summary>
	/// <param name="propitem">The <see cref="PropertyItem"/> to be stored.</param>
	/// <remarks>An item with the same ID is replaced; the codecs write the items the format can hold on save.</remarks>
	public void SetPropertyItem(PropertyItem propitem)
	{
		Arguments.ThrowIfNull(propitem);
		this.ThrowIfDisposed();
		byte[] value = propitem.Value ?? [];
		int length = MathCompat.Clamp(propitem.Len, 0, value.Length);
		PropertyEntry entry = new(propitem.Id, propitem.Type, value.AsSpan(0, length).ToArray());
		int index = this.properties.FindIndex(p => p.Id == propitem.Id);
		if (index >= 0)
		{
			this.properties[index] = entry;
		}
		else
		{
			this.properties.Add(entry);
		}
	}

	/// <summary>
	/// Returns a thumbnail for this <see cref="Image"/>.
	/// </summary>
	/// <param name="thumbWidth">The width, in pixels, of the requested thumbnail image.</param>
	/// <param name="thumbHeight">The height, in pixels, of the requested thumbnail image.</param>
	/// <param name="callback">A <see cref="GetThumbnailImageAbort"/> delegate. It is not called, as in GDI+.</param>
	/// <param name="callbackData">Must be <see cref="IntPtr.Zero"/>.</param>
	/// <returns>An <see cref="Image"/> that represents the thumbnail.</returns>
	/// <remarks>
	/// <para>
	/// As GDI+ documents it: when the image carries an embedded thumbnail (a JPEG whose EXIF IFD1 holds a JPEG
	/// thumbnail), that thumbnail is scaled to the requested size, and the image itself is not decoded; otherwise, or
	/// when the embedded thumbnail is missing, too large or does not decode, the image is scaled. When both sizes are
	/// 0, the size is the embedded thumbnail's own size, or 120 x 120 pixels without one.
	/// </para>
	/// <para>
	/// As in GDI+ (real GDI+ 10.0.26100, corpus cases codecs/thumbnail-exif-*): the thumbnail is a 32bpp premultiplied
	/// ARGB bitmap, except that the embedded thumbnail at its own size is returned as decoded (24bpp RGB for a colour
	/// JPEG); the embedded thumbnail is stretched to the requested size, whatever its aspect ratio; it is the one of
	/// the file, so removing or changing the PropertyTagThumbnailData property item does not change it; once the
	/// pixels of the image were written (a <see cref="Graphics"/>, <see cref="Bitmap.SetPixel"/>, a writable lock, ...)
	/// the thumbnail shows the image instead.
	/// </para>
	/// </remarks>
	public Image GetThumbnailImage(int thumbWidth, int thumbHeight, GetThumbnailImageAbort? callback, IntPtr callbackData)
	{
		bool ownSize = thumbWidth == 0 && thumbHeight == 0;
		if (!ownSize && (thumbWidth <= 0 || thumbHeight <= 0))
		{
			throw GdiPlusStatus.OutOfMemory();
		}

		if (this.DecodeEmbeddedThumbnail() is { } embedded)
		{
			if (ownSize || (thumbWidth == embedded.Width && thumbHeight == embedded.Height))
			{
				return new Bitmap(embedded);
			}

			using Bitmap thumbnail = new(embedded);
			return Bitmap.CreateThumbnail(thumbnail, thumbWidth, thumbHeight);
		}

		// GDI+ parity: unverified (the size of the image itself is scaled into a new bitmap too, not cloned).
		return ownSize ? Bitmap.CreateThumbnail(this, 120, 120) : Bitmap.CreateThumbnail(this, thumbWidth, thumbHeight);
	}

	/// <summary>
	/// Decodes the embedded EXIF thumbnail of a JPEG (EXIF 2.3 section 4.5.4 and 4.6.5: IFD1 with
	/// JPEGInterchangeFormat/JPEGInterchangeFormatLength, a baseline JPEG stream), or returns <see langword="null"/> when
	/// there is none or it cannot be used. Never decodes the image itself.
	/// </summary>
	/// <returns>The thumbnail pixels, or <see langword="null"/>.</returns>
	/// <remarks>
	/// <para>
	/// The thumbnail comes from untrusted data: its offset and length were bounds-checked when the EXIF block was read
	/// (<see cref="JpegExif.Read"/>, which returns it only when it lies inside the APP1 segment), it must start with a
	/// JPEG SOI marker, have at most <see cref="MaxEmbeddedThumbnailPixels"/> pixels (an EXIF thumbnail is 160 x 120
	/// by recommendation; a large one is not worth decoding in place of a reduced decode of the image) and decode;
	/// any failure falls back to scaling the image.
	/// </para>
	/// <para>
	/// As in GDI+ (real GDI+ 10.0.26100, corpus cases codecs/thumbnail-exif-*): the thumbnail is the one of the file,
	/// not the PropertyTagThumbnailData property item (RemovePropertyItem(0x501B) keeps it in use; a Bitmap copy of the
	/// JPEG has neither); a JPEG whose pixels were written after loading (thumbnail-exif-after-drawing: a Graphics drew
	/// into it) has none. A thumbnail whose stream runs past the APP1 segment, does not start at a JPEG SOI or does
	/// not decode is not used (-length-out-of-range, -offset-zero, -not-jpeg, -corrupt-data), and neither is the
	/// thumbnail of a truncated IFD1 (-truncated-ifd1).
	/// GDI+ parity: unverified (non-JPEG images: a TIFF IFD1 or a property item set with SetPropertyItem on a bitmap
	/// of another format is not used; pixels only read, by GetPixel or a read-only lock, keep the thumbnail in use).
	/// </para>
	/// </remarks>
	private PixelBuffer? DecodeEmbeddedThumbnail()
	{
		this.ThrowIfDisposed();
		byte[]? data = this.embeddedThumbnail;
		if (this.rawFormat != RawFormats.Jpeg || this.pixelsWritten)
		{
			return null;
		}

		if (data is not { Length: >= 4 } || data[0] != 0xFF || data[1] != 0xD8)
		{
			return null;
		}

		try
		{
			DecodedImage decoded = JpegDecoder.Decode(data, data.Length, EmbeddedThumbnailLimits, out _);
			return decoded.Frames.Count > 0 ? decoded.Frames[0].Pixels : null;
		}
		catch (Exception e) when (e is InvalidDataException or NotSupportedException or EndOfStreamException or OverflowException or ArgumentException)
		{
			return null;
		}
	}

	/// <summary>
	/// Rotates, flips, or rotates and flips the Image.
	/// </summary>
	/// <param name="rotateFlipType">A <see cref="RotateFlipType"/> member that specifies the type of rotation and flip to apply to the image.</param>
	/// <remarks>
	/// The <see cref="RotateFlipType"/> method rotates the image clockwise. Every pixel format is supported,
	/// including the indexed ones, as in GDI+.
	/// </remarks>
	public void RotateFlip(RotateFlipType rotateFlipType)
		=> this.RotateFlipCore(rotateFlipType);

	/// <summary>
	/// Saves this <see cref="Image"/> to the specified <paramref name="stream"/> in its <see cref="RawFormat"/>,
	/// or as PNG when the format has no encoder.
	/// </summary>
	/// <param name="stream">Stream to save the image to.</param>
	/// <remarks>An <see cref="SvgImage"/> writes its original SVG bytes.</remarks>
	public void Save(Stream stream)
	{
		ImageFormat format = this.RawFormat;
		if (this.TrySaveSvg(stream, format))
		{
			return;
		}

		this.Save(stream, format.FindEncoder() ?? ImageFormat.Png.FindEncoder()!, null);
	}

	/// <summary>
	/// Saves this <see cref="Image"/> to the specified file in its <see cref="RawFormat"/>, or as PNG when the format
	/// has no encoder (an image created in memory), as GDI+ does.
	/// </summary>
	/// <param name="filename">File name, or full path, to the save the image to.</param>
	public void Save(string filename)
		=> this.Save(filename, this.RawFormat);

	/// <summary>
	/// Saves this <see cref="Image"/> to the specified file in the specified <paramref name="format"/>, or as PNG when
	/// the format has no encoder.
	/// </summary>
	/// <param name="filename">File name, or full path, to the save the image to.</param>
	/// <param name="format">Format of the image file.</param>
	/// <remarks>An <see cref="SvgImage"/> saved as <see cref="ImageFormat.Svg"/> writes its original SVG bytes.</remarks>
	public void Save(string filename, ImageFormat format)
	{
		Arguments.ThrowIfNull(format);
		if (format.Guid == ImageFormat.Svg.Guid && this is SvgImage svg)
		{
			Arguments.ThrowIfNull(filename);
			_ = svg.Document; // a disposed image throws before the file is created
			using FileStream file = new(filename, FileMode.Create, FileAccess.Write, FileShare.None);
			svg.WriteOriginal(file);
			return;
		}

		if (format.Guid == ImageFormat.Pdf.Guid && this is Pdf.PdfImage pdf)
		{
			Arguments.ThrowIfNull(filename);
			this.ThrowIfDisposed();
			using FileStream file = new(filename, FileMode.Create, FileAccess.Write, FileShare.None);
			pdf.WriteOriginal(file);
			return;
		}

		ImageCodecInfo codec = format.FindEncoder() ?? ImageFormat.Png.FindEncoder()!;
		this.Save(filename, codec, null);
	}

	/// <summary>
	/// Saves this <see cref="Image"/> to the specified file with the specified encoder and parameters.
	/// </summary>
	/// <param name="filename">File name, or full path, to the save the image to.</param>
	/// <param name="encoder">The encoder.</param>
	/// <param name="encoderParams">The encoder parameters, or <see langword="null"/>.</param>
	/// <remarks>
	/// <see cref="Imaging.Encoder.SaveFlag"/> with <see cref="EncoderValue.MultiFrame"/> (TIFF, GIF) keeps the file open
	/// until <see cref="SaveAdd(EncoderParameters)"/> with <see cref="EncoderValue.Flush"/> (or
	/// <see cref="SaveAdd(Image, EncoderParameters)"/> with <see cref="EncoderValue.LastFrame"/>) writes and closes it,
	/// as in GDI+.
	/// </remarks>
	public void Save(string filename, ImageCodecInfo encoder, EncoderParameters? encoderParams)
	{
		Arguments.ThrowIfNull(filename);
		Arguments.ThrowIfNull(encoder);
		this.ThrowIfDisposed();
		FileStream stream = new(filename, FileMode.Create, FileAccess.Write, FileShare.None);
		bool owned = false;
		try
		{
			owned = this.SaveCore(stream, encoder, encoderParams, ownStream: true);
		}
		finally
		{
			if (!owned)
			{
				stream.Dispose();
			}
		}
	}

	/// <summary>
	/// Saves this <see cref="Image"/> to the specified <paramref name="stream"/> in the specified <paramref name="format"/>.
	/// </summary>
	/// <param name="stream">Stream to save the image to.</param>
	/// <param name="format">Format of the image stream.</param>
	/// <exception cref="ArgumentNullException">The format is <see langword="null"/> or has no encoder (for example <see cref="ImageFormat.MemoryBmp"/>), as in GDI+.</exception>
	/// <remarks>An <see cref="SvgImage"/> saved as <see cref="ImageFormat.Svg"/> writes its original SVG bytes.</remarks>
	public void Save(Stream stream, ImageFormat format)
	{
		Arguments.ThrowIfNull(format);
		if (this.TrySaveSvg(stream, format))
		{
			return;
		}

		ImageCodecInfo codec = format.FindEncoder() ?? throw new ArgumentNullException("encoder");
		this.Save(stream, codec, null);
	}

	/// <summary>
	/// Saves this <see cref="Image"/> to the specified stream with the specified encoder and parameters.
	/// </summary>
	/// <param name="stream">Stream to save the image to.</param>
	/// <param name="encoder">The encoder.</param>
	/// <param name="encoderParams">The encoder parameters, or <see langword="null"/>. <see cref="Imaging.Encoder.SaveFlag"/> with <see cref="EncoderValue.MultiFrame"/> starts a multi-frame file completed by <see cref="SaveAdd(EncoderParameters)"/>.</param>
	public void Save(Stream stream, ImageCodecInfo encoder, EncoderParameters? encoderParams)
	{
		Arguments.ThrowIfNull(stream);
		Arguments.ThrowIfNull(encoder);
		this.ThrowIfDisposed();
		this.SaveCore(stream, encoder, encoderParams);
	}

	/// <summary>
	/// Adds a frame to the file or stream specified in a previous call to the <c>Save</c> method with
	/// <see cref="EncoderValue.MultiFrame"/>: <see cref="EncoderValue.Flush"/> completes the file.
	/// </summary>
	/// <param name="encoderParams">The parameters (<see cref="Imaging.Encoder.SaveFlag"/>).</param>
	/// <remarks>
	/// <see cref="EncoderValue.FrameDimensionPage"/> or <see cref="EncoderValue.FrameDimensionTime"/> adds the active
	/// frame of this image again; <see cref="EncoderValue.Flush"/> writes the file. SDM writes animated GIFs this way
	/// too (see <see cref="SaveAdd(Image, EncoderParameters)"/>).
	/// </remarks>
	public void SaveAdd(EncoderParameters? encoderParams)
	{
		MultiFrameSaveSession session = this.saveSession ?? throw new ExternalException("A generic error occurred in GDI+.");
		long? flag = encoderParams?.Find(Imaging.Encoder.SaveFlag)?.GetInteger();
		if (flag == (long)EncoderValue.Flush)
		{
			this.saveSession = null;
			session.Complete();
		}
		else if (flag is (long)EncoderValue.FrameDimensionPage or (long)EncoderValue.FrameDimensionTime or (long)EncoderValue.FrameDimensionResolution)
		{
			// The GDI+ SaveAdd example: select another frame of this image, then add it.
			session.Add(this);
		}
	}

	/// <summary>
	/// Adds a frame to the file or stream specified in a previous call to the <c>Save</c> method with
	/// <see cref="EncoderValue.MultiFrame"/>.
	/// </summary>
	/// <param name="image">The image whose active frame is added.</param>
	/// <param name="encoderParams">The parameters (<see cref="Imaging.Encoder.SaveFlag"/>; <see cref="EncoderValue.LastFrame"/> or <see cref="EncoderValue.Flush"/> completes the file).</param>
	/// <remarks>
	/// <para><b>GIF.</b> As GDI+ (goldens <c>codecs/gif-saveadd-file</c> and <c>-stream</c>), <c>Save(MultiFrame)</c>,
	/// <c>SaveAdd</c> and <c>Flush</c> succeed, but the file loads back as one frame that shows the last image added.</para>
	/// <para><b>Animated GIF (SDM extension, opt-in).</b> The GDI+ documentation states that SaveAdd cannot add frames
	/// to an animated GIF. With the <see cref="AppContext"/> switch <c>System.Drawing.Managed.GifSaveAddFrames</c> set
	/// to <see langword="true"/> SDM writes an animation: <c>Save(stream, gifEncoder, SaveFlag = MultiFrame)</c>, then
	/// <c>SaveAdd(frame, SaveFlag = FrameDimensionTime)</c> per frame, then <c>SaveAdd(SaveFlag = Flush)</c> writes a
	/// GIF89a animation. The frame delays come from the first image's <c>PropertyTagFrameDelay</c> (0x5100, one LONG per
	/// frame in 1/100 s, the last value repeats), the loop count from its <c>PropertyTagLoopCount</c> (0x5101, a SHORT;
	/// without it the NETSCAPE2.0 extension is not written and viewers play the animation once). Set both with
	/// <see cref="SetPropertyItem(PropertyItem)"/> before the first <c>Save</c>. Each frame is quantized like a
	/// single-image GIF save. Saving an animated GIF loaded from a file as GIF (without <c>MultiFrame</c>) also keeps all
	/// of its frames, delays and loop count.</para>
	/// <para><b>Animated PNG (SDM extension).</b> The same calls with the PNG encoder write an animated PNG when the
	/// first image has a <c>PropertyTagFrameDelay</c> item, which sets the delays as for GIF; <c>PropertyTagLoopCount</c>
	/// sets how often it plays (forever without it). Saving an animated PNG loaded from a file as PNG keeps its frames,
	/// delays and loop count.</para>
	/// </remarks>
	public void SaveAdd(Image image, EncoderParameters? encoderParams)
	{
		Arguments.ThrowIfNull(image);
		MultiFrameSaveSession session = this.saveSession ?? throw new ExternalException("A generic error occurred in GDI+.");
		session.Add(image);
		long? flag = encoderParams?.Find(Imaging.Encoder.SaveFlag)?.GetInteger();
		if (flag is (long)EncoderValue.LastFrame or (long)EncoderValue.Flush)
		{
			this.saveSession = null;
			session.Complete();
		}
	}

	/// <summary>
	/// Decodes a frame other than the one the file was loaded with. A file is accepted when its first frame is valid,
	/// so a damaged later frame is found here: it is reported as GDI+ reports a frame that it cannot read, with the
	/// decoder's exception as the cause.
	/// </summary>
	/// <param name="provider">The frames.</param>
	/// <param name="index">The frame index.</param>
	/// <returns>A new buffer the caller owns.</returns>
	/// <exception cref="ExternalException">The data of the frame is not valid.</exception>
	private static PixelBuffer DecodeFrame(ImageFrameProvider provider, int index)
	{
		try
		{
			return provider.Decode(index);
		}
		catch (Exception e) when (ImageCodecs.IsMalformedData(e))
		{
			throw new ExternalException("A generic error occurred in GDI+.", e);
		}
	}

	/// <summary>
	/// Selects the active frame of the specified dimension and index.
	/// </summary>
	/// <param name="dimension">A <see cref="FrameDimension"/> that specifies the dimension type.</param>
	/// <param name="frameIndex">The index of the active frame.</param>
	/// <returns>Always returns 0.</returns>
	/// <remarks>
	/// <para>The frame is decoded when it is selected; changes made to the previous frame are discarded, as in GDI+.</para>
	/// <para>As GDI+ (golden <c>codecs/gif-frame-dimension-errors</c>), the dimension is not checked: frame 0 of the Page
	/// or Resolution dimension of a GIF, or of the Time dimension of a PNG, is selected and returns 0. A negative index
	/// or one past the last frame throws <see cref="ExternalException"/>.</para>
	/// </remarks>
	/// <exception cref="ExternalException">The index is negative or not less than the number of frames, or the data of
	/// the frame is not valid: the image then stays on the frame that was active.</exception>
	/// <exception cref="InvalidOperationException">The pixels of the active frame are locked by <c>LockBits</c>.</exception>
	public int SelectActiveFrame(FrameDimension dimension, int frameIndex)
	{
		Arguments.ThrowIfNull(dimension);
		this.ThrowIfDisposed();
		if (frameIndex < 0 || frameIndex >= this.FrameCountCore)
		{
			throw new ExternalException("A generic error occurred in GDI+.");
		}

		if (this.SelectFrameCore(frameIndex))
		{
			this.activeFrameIndex = frameIndex;
			return 0;
		}

		if (frameIndex != this.activeFrameIndex && this.frames != null)
		{
			PixelBuffer current = this.CurrentRaster;

			// Reject the selection before the decode when LockBits holds the pixels: ReplaceRaster would refuse the new frame.
			ThrowIfLocked(current);
			PixelBuffer next = DecodeFrame(this.frames, frameIndex);
			try
			{
				if (next.DpiX == 96f && next.DpiY == 96f)
				{
					next.DpiX = current.DpiX;
					next.DpiY = current.DpiY;
				}

				// The check is repeated under the lock, in case LockBits was called while the frame was decoded.
				this.ReplaceRaster(next);
			}
			catch
			{
				next.Release();
				throw;
			}

			this.activeFrameIndex = frameIndex;
			if (this.frames.GetProperties(frameIndex) is List<PropertyEntry> pageProperties)
			{
				// TIFF pages carry their own property items, as in GDI+.
				this.properties = pageProperties;
			}
		}

		return 0;
	}

	/// <inheritdoc/>
	void ISerializable.GetObjectData(SerializationInfo si, StreamingContext context)
	{
		using MemoryStream stream = new();
		this.Save(stream);
		si.AddValue("Data", stream.ToArray(), typeof(byte[]));
		if (this is SvgImage { TintColor: { IsEmpty: false } tint })
		{
			// The tint is also in the SVG bytes (its processing instruction); this value is a safety net for readers
			// of the serialized data.
			si.AddValue("TintColor", tint.ToArgb());
		}
	}

	/// <summary>
	/// Returns the pixels of the active frame for <see cref="Graphics"/>, which draws straight into them.
	/// </summary>
	/// <returns>The pixel buffer.</returns>
	internal PixelBuffer GetDrawingBuffer()
	{
		// GDI+ goldens: a Graphics keeps drawing into the pixels of an image disposed after it was created.
		return this.isDisposed && this.graphicsCount > 0 && this.raster != null ? this.raster : this.CurrentRaster;
	}

	/// <summary>
	/// Gets whether the pixels of this image have not been decoded yet (a JPEG decoded on first use), so that a draw
	/// that reduces it enough can use <see cref="GetReducedRaster"/> instead of decoding it at full size. Throws for a
	/// disposed image, as <see cref="Raster"/> does.
	/// </summary>
	/// <returns><see langword="true"/> when <see cref="GetReducedRaster"/> can be used.</returns>
	internal bool IsDecodePending() => this.PendingHeader is not null;

	/// <summary>
	/// Returns the image decoded at 1/<paramref name="scale"/> of its size (each pixel the mean of a
	/// <paramref name="scale"/> × <paramref name="scale"/> square), for a draw that reduces the image at least as much,
	/// or <see langword="null"/> when the image has been decoded at full size in the meantime (use <see cref="Raster"/>).
	/// </summary>
	/// <param name="scale">2, 4 or 8.</param>
	/// <returns>The reduced pixels, which must not be modified; the last ones are kept for the next draw.</returns>
	internal PixelBuffer? GetReducedRaster(int scale)
	{
		this.ThrowIfDisposed();
		if (Volatile.Read(ref this.reduced) is { } cached && cached.Scale == scale)
		{
			return cached.Pixels;
		}

		lock (this.syncLock)
		{
			if (this.raster != null || this.deferred is not { } source)
			{
				return null;
			}

			if (this.reduced is { } current && current.Scale == scale)
			{
				return current.Pixels;
			}

			PixelBuffer pixels = source.Decode(scale);
			Volatile.Write(ref this.reduced, new ReducedRaster(scale, pixels));
			return pixels;
		}
	}

	/// <summary>Records that a <see cref="Graphics"/> draws on this image (it keeps the pixels alive after disposal).</summary>
	internal void AttachGraphics()
	{
		lock (this.syncLock)
		{
			this.graphicsCount++;
			this.pixelsWritten = true;
		}
	}

	/// <summary>Records that a <see cref="Graphics"/> of this image was disposed.</summary>
	internal void DetachGraphics()
	{
		lock (this.syncLock)
		{
			--this.graphicsCount;
		}
	}

	/// <summary>Throws the exception GDI+ reports (status WrongState) for an operation on pixels that <c>LockBits</c> holds.</summary>
	/// <param name="buffer">The pixels.</param>
	/// <exception cref="InvalidOperationException">The pixels are locked.</exception>
	internal static void ThrowIfLocked(PixelBuffer buffer)
	{
		if (buffer.IsLocked)
		{
			throw new InvalidOperationException("Bitmap region is already locked.");
		}
	}

	/// <summary>Replaces the pixels of the active frame (RotateFlip, MakeTransparent, frame selection).</summary>
	/// <param name="buffer">The new pixels, owned by the image from now on.</param>
	/// <exception cref="InvalidOperationException">The current pixels are locked by <c>LockBits</c>: the user's edits
	/// would be written to an orphaned buffer.</exception>
	internal void ReplaceRaster(PixelBuffer buffer)
	{
		lock (this.syncLock)
		{
			if (this.raster is { } current)
			{
				ThrowIfLocked(current);
			}

			this.raster = buffer;
			this.pixelsWritten = true;
		}
	}

	/// <summary>Copies the metadata of another image (format, frames, property items) to this one.</summary>
	/// <param name="source">The source image.</param>
	private protected void CopyMetadataFrom(Image source)
	{
		this.rawFormat = source.rawFormat;
		this.frames = source.frames;
		this.activeFrameIndex = source.activeFrameIndex;
		this.properties = new List<PropertyEntry>(source.properties);
		this.embeddedThumbnail = source.pixelsWritten ? null : source.embeddedThumbnail;
		this.decoded = source.decoded;
		this.hasRealDpi = source.hasRealDpi;
		this.opaqueFile = source.opaqueFile;
		this.lossless = source.lossless;
	}

	/// <summary>
	/// Drops the raster created by <see cref="CreateRaster"/>, so that the next use creates it again (an
	/// <see cref="SvgImage"/> whose tint changed). The old pixels are left to the garbage collector, since a reader
	/// may still hold them.
	/// </summary>
	private protected void ResetRaster()
	{
		lock (this.syncLock)
		{
			Volatile.Write(ref this.raster, null);
		}
	}

	/// <summary>
	/// Creates the raster of an image created without one (see <see cref="Image()"/>).
	/// </summary>
	/// <returns>The raster, which this image owns.</returns>
	/// <remarks>The base implementation decodes a JPEG whose decode was deferred.</remarks>
	private protected virtual PixelBuffer CreateRaster()
		=> this.deferred is { } source ? source.Decode(1) : throw new InvalidOperationException("The image has no pixel data.");

	/// <summary>
	/// Makes another frame active in a subclass that keeps its own frames (the pages of a
	/// <see cref="Pdf.PdfImage"/>).
	/// </summary>
	/// <param name="frameIndex">The frame index, already checked.</param>
	/// <returns><see langword="true"/> when the subclass selected the frame.</returns>
	private protected virtual bool SelectFrameCore(int frameIndex) => false;

	/// <summary>Creates a copy of this image.</summary>
	/// <returns>The copy: a <see cref="Bitmap"/> with the same pixels, pixel format, frames and property items.</returns>
	private protected virtual Image CloneCore()
	{
		if (this.TryShareDeferred() is { } source)
		{
			// A JPEG not decoded yet: the copy decodes the same (immutable) file on first use, as one more owner.
			Bitmap lazy = new(new DecodedImageData(source, this.rawFormat));
			lazy.CopyMetadataFrom(this);
			return lazy;
		}

		Bitmap copy = new(this.Raster.Clone());
		copy.CopyMetadataFrom(this);
		return copy;
	}

	/// <summary>
	/// Returns a copy of the JPEG file of an image whose pixels were never decoded (so never changed), with its header,
	/// or <see langword="null"/>. A PDF page embeds such a file as it is.
	/// </summary>
	/// <returns>The file and its header, or <see langword="null"/>.</returns>
	internal (byte[] File, Engine.Codecs.Jpeg.JpegHeader Header)? TryCopyUndecodedJpeg()
	{
		if (this.TryShareDeferred() is not { } source)
		{
			return null;
		}

		try
		{
			return (source.CopyFile(), source.Header);
		}
		finally
		{
			source.Release();
		}
	}

	/// <summary>
	/// Returns a copy of the pixels of a frame: the active frame as it is now (with what was drawn on it), other frames
	/// as they were decoded. The active frame does not change.
	/// </summary>
	/// <param name="index">The frame index, less than <see cref="FrameCount"/>.</param>
	/// <returns>A new buffer the caller owns.</returns>
	internal PixelBuffer CopyFramePixels(int index)
	{
		if (this is Pdf.PdfImage pdf)
		{
			return pdf.RenderPage(index, 1);
		}

		if (index == this.activeFrameIndex || this.frames == null)
		{
			return this.Raster.Clone();
		}

		PixelBuffer pixels = DecodeFrame(this.frames, index);
		if (pixels.DpiX == 96f && pixels.DpiY == 96f)
		{
			pixels.DpiX = this.CurrentRaster.DpiX;
			pixels.DpiY = this.CurrentRaster.DpiY;
		}

		return pixels;
	}

	/// <summary>
	/// Returns the deferred JPEG of an image not decoded yet with one more owner (the caller's), else
	/// <see langword="null"/>. The owner is added under the image lock, so a concurrent full decode cannot give the
	/// file bytes back in between.
	/// </summary>
	private DeferredJpeg? TryShareDeferred()
	{
		this.ThrowIfDisposed();
		lock (this.syncLock)
		{
			return this.raster == null && this.deferred is { } source && source.TryAddOwner() ? source : null;
		}
	}

	/// <summary>Rotates, flips, or rotates and flips the raster.</summary>
	/// <param name="rotateFlipType">The rotation and flip.</param>
	private protected virtual void RotateFlipCore(RotateFlipType rotateFlipType)
	{
		if ((uint)rotateFlipType > 7)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, nameof(rotateFlipType));
		}

		PixelBuffer source = this.Raster;
		if (rotateFlipType == RotateFlipType.RotateNoneFlipNone)
		{
			return;
		}

		PixelBuffer rotated = PixelOperations.RotateFlip(source, (RotateFlipKind)rotateFlipType);
		if (source.IsExternal && rotated.Width == source.Width)
		{
			// a bitmap over caller memory keeps using it, as GDI+ does when the size does not change.
			for (int y = 0; y < rotated.Height; y++)
			{
				rotated.Row(y).CopyTo(source.Row(y));
			}

			return;
		}

		this.ReplaceRaster(rotated);
	}

	/// <summary>Throws the <see cref="ArgumentException"/> GDI+ reports for a disposed image.</summary>
	private protected void ThrowIfDisposed()
	{
		if (this.isDisposed)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter);
		}
	}

	/// <summary>Reads a stream from its current position to its end.</summary>
	/// <param name="stream">The stream.</param>
	/// <returns>The bytes.</returns>
	private protected static byte[] ReadStream(Stream stream)
	{
		try
		{
			return CodecInput.ReadAll(stream);
		}
		catch (InvalidDataException e)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, e);
		}
	}

	/// <summary>
	/// Reads a stream from its current position to its end for decoding. A JPEG file of 85 000 bytes or more (the
	/// large-object-heap threshold) from a seekable stream is read into a pooled array and decoded here
	/// (<see cref="ImageCodecs.DecodePooledJpeg"/>): the array goes back to <see cref="ArrayBuffers{T}"/> when the
	/// image is decoded at full size or disposed, so repeated loads of large photos reuse it. Other data is returned as
	/// an array of its exact length.
	/// </summary>
	/// <param name="stream">The stream.</param>
	/// <param name="useEmbeddedColorManagement">Whether the colors of a decoded JPEG file are converted to sRGB (see <see cref="ColorManagement"/>).</param>
	/// <param name="jpeg">The decoded JPEG file when the result is <see langword="null"/>.</param>
	/// <returns>The bytes, or <see langword="null"/> when <paramref name="jpeg"/> was decoded.</returns>
	/// <exception cref="ArgumentException">The data is too large, or is a JPEG file that is not valid.</exception>
	private protected static byte[]? ReadForDecode(Stream stream, bool useEmbeddedColorManagement, out DecodedImageData? jpeg)
	{
		jpeg = null;
		byte[]? rented;
		int length;
		try
		{
			rented = CodecInput.TryReadPooled(stream, ArrayBuffers.LargeObjectBytes, out length);
		}
		catch (InvalidDataException e)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, e);
		}

		if (rented == null)
		{
			return ReadStream(stream);
		}

		// The same tests, in the same order, as FromData and DecodeBitmapData: metafile signatures first.
		ReadOnlySpan<byte> file = rented.AsSpan(0, length);
		if (!IsMetafile(file) && ImageCodecs.Identify(file) == RawFormats.Jpeg)
		{
			jpeg = ManageColors(ImageCodecs.DecodePooledJpeg(rented, length), useEmbeddedColorManagement);
			return null;
		}

		byte[] exact = file.ToArray();
		ArrayBuffers<byte>.Return(rented);
		return exact;
	}

	/// <summary>Reads and decodes a stream for the <see cref="Bitmap"/> constructors (see <see cref="ReadForDecode"/>).</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="useEmbeddedColorManagement">Whether the colors are converted to sRGB (see <see cref="ColorManagement"/>).</param>
	/// <returns>The decoded image.</returns>
	private protected static DecodedImageData DecodeBitmapStream(Stream stream, bool useEmbeddedColorManagement)
		=> ReadForDecode(stream, useEmbeddedColorManagement, out DecodedImageData? jpeg) is byte[] data ? DecodeBitmapData(data, useEmbeddedColorManagement) : jpeg!;

	/// <summary>Converts the colors of decoded data to sRGB when color management applies (see <see cref="ColorManagement"/>).</summary>
	/// <param name="data">The decoded data.</param>
	/// <param name="useEmbeddedColorManagement">The argument of the load.</param>
	/// <returns><paramref name="data"/>.</returns>
	private protected static DecodedImageData ManageColors(DecodedImageData data, bool useEmbeddedColorManagement)
	{
		if (ColorManagement.IsOn(useEmbeddedColorManagement))
		{
			ColorManagement.Apply(data);
		}

		return data;
	}

	/// <summary>
	/// Decodes image data into a new image: a <see cref="Metafile"/> for WMF (placeable or not) and EMF/EMF+ data,
	/// as GDI+ does, an <see cref="SvgImage"/> for SVG data (beyond GDI+), a <see cref="Bitmap"/> otherwise.
	/// </summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="useEmbeddedColorManagement">Whether the colors of a raster image are converted to sRGB (see <see cref="ColorManagement"/>).</param>
	/// <returns>The image.</returns>
	/// <exception cref="ArgumentException">The data is not a valid image.</exception>
	private protected static Image FromData(byte[] data, bool useEmbeddedColorManagement)
	{
		if (IsMetafile(data))
		{
			return new Metafile(data);
		}

		if (IsSvg(data))
		{
			return new SvgImage(data);
		}

		if (IsPdf(data))
		{
			return new Pdf.PdfImage(data);
		}

		return new Bitmap(ManageColors(ImageCodecs.Decode(data), useEmbeddedColorManagement));
	}

	/// <summary>
	/// Decodes image data for the <see cref="Bitmap"/> constructors. GDI+ rasterizes a metafile at its size in pixels
	/// (a <see cref="ImageFormat.MemoryBmp"/> bitmap).
	/// </summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="useEmbeddedColorManagement">Whether the colors of a raster image are converted to sRGB (see <see cref="ColorManagement"/>).</param>
	/// <returns>The decoded image.</returns>
	/// <exception cref="ArgumentException">The data is not a valid image.</exception>
	private protected static DecodedImageData DecodeBitmapData(byte[] data, bool useEmbeddedColorManagement)
	{
		if (IsMetafile(data))
		{
			using Metafile metafile = new(data);
			return new DecodedImageData(metafile.Rasterize(metafile.Width, metafile.Height), RawFormats.MemoryBmp);
		}

		if (IsSvg(data))
		{
			// beyond GDI+: an SVG document is rendered at its size in pixels, as a metafile is played.
			using SvgImage svg = new(data);
			return new DecodedImageData(svg.Rasterize(svg.Width, svg.Height), RawFormats.MemoryBmp);
		}

		if (IsPdf(data))
		{
			// beyond GDI+: the first page of a PDF document is rendered at 96 dpi.
			using Pdf.PdfImage pdf = new(data);
			return new DecodedImageData(pdf.RenderPage(0, 1), RawFormats.MemoryBmp);
		}

		return ManageColors(ImageCodecs.Decode(data), useEmbeddedColorManagement);
	}

	/// <summary>
	/// Returns <see langword="true"/> when the data starts with the signature of a metafile that SDM plays: a WMF
	/// (placeable key or META_HEADER, [MS-WMF] 2.3.2) or an EMF (EMR_HEADER with " EMF" at offset 40, [MS-EMF] 2.3.4.2).
	/// The metafile signatures are checked before the raster codecs.
	/// </summary>
	/// <param name="data">The file bytes.</param>
	/// <returns><see langword="true"/> for WMF or EMF data.</returns>
	private static bool IsMetafile(ReadOnlySpan<byte> data)
		=> Imaging.Metafiles.WmfHeader.HasSignature(data) || Imaging.Metafiles.EmfHeader.HasSignature(data);

	/// <summary>
	/// Returns <see langword="true"/> when the data is an SVG document (plain or gzip-compressed) by its content
	/// (<see cref="SvgImageSniffer"/>). Checked only after the metafile and raster signatures fail, so the detection
	/// of the other formats is unchanged.
	/// </summary>
	/// <param name="data">The file bytes.</param>
	/// <returns><see langword="true"/> for SVG data.</returns>
	private static bool IsSvg(byte[] data)
		=> ImageCodecs.Identify(data) == Guid.Empty && SvgImageSniffer.IsSvg(data);

	/// <summary>
	/// Returns <see langword="true"/> when the data is a PDF document: no other format's signature and the PDF header
	/// (<c>%PDF-</c>) in the first kilobyte (PDF specification 7.5.2).
	/// </summary>
	/// <param name="data">The file bytes.</param>
	/// <returns><see langword="true"/> for PDF data.</returns>
	private static bool IsPdf(byte[] data)
	{
		ReadOnlySpan<byte> head = data.AsSpan(0, Math.Min(data.Length, 1024));
		return head.IndexOf("%PDF-"u8) >= 0 && ImageCodecs.Identify(data) == Guid.Empty;
	}

	/// <summary>
	/// Writes the original bytes of an <see cref="SvgImage"/> saved as <see cref="ImageFormat.Svg"/>, or of a
	/// <see cref="Pdf.PdfImage"/> saved as <see cref="ImageFormat.Pdf"/>.
	/// </summary>
	/// <param name="stream">The stream.</param>
	/// <param name="format">The requested format.</param>
	/// <returns><see langword="true"/> when the image was saved.</returns>
	private bool TrySaveSvg(Stream stream, ImageFormat format)
	{
		if (format.Guid == ImageFormat.Pdf.Guid && this is Pdf.PdfImage pdf)
		{
			Arguments.ThrowIfNull(stream);
			pdf.WriteOriginal(stream);
			return true;
		}

		if (format.Guid != ImageFormat.Svg.Guid || this is not SvgImage svg)
		{
			return false;
		}

		Arguments.ThrowIfNull(stream);
		svg.WriteOriginal(stream);
		return true;
	}

	/// <summary>Initializes the image from decoded data.</summary>
	/// <param name="data">The decoded data.</param>
	private protected void InitializeFrom(DecodedImageData data)
	{
		this.raster = data.FirstFrame;
		this.deferred = data.Deferred;
		this.frames = data.Frames;
		this.rawFormat = data.RawFormat;
		this.properties = new List<PropertyEntry>(data.Properties);
		this.embeddedThumbnail = data.EmbeddedThumbnail;
		this.decoded = true;
		this.hasRealDpi = data.HasRealDpi;
		this.opaqueFile = data.Opaque;
		this.lossless = data.Lossless;
	}

	private static ImageFormat KnownFormat(Guid guid)
	{
		foreach (ImageFormat format in new[] { ImageFormat.MemoryBmp, ImageFormat.Bmp, ImageFormat.Png, ImageFormat.Jpeg, ImageFormat.Gif, ImageFormat.Tiff, ImageFormat.Icon, ImageFormat.Emf, ImageFormat.Wmf, ImageFormat.Exif, ImageFormat.Webp, ImageFormat.Jpeg2000, ImageFormat.Psd, ImageFormat.JpegXl })
		{
			if (format.Guid == guid)
			{
				return format;
			}
		}

		return new ImageFormat(guid);
	}

	private static PropertyItem ToPropertyItem(PropertyEntry entry) => new()
	{
		Id = entry.Id,
		Type = entry.Type,
		Len = entry.Value.Length,
		Value = (byte[])entry.Value.Clone(),
	};

	private static bool HasTranslucentEntry(ReadOnlySpan<uint> palette)
	{
		foreach (uint c in palette)
		{
			if (c >> 24 != 0xFF)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Saves the image, or starts a multi-frame file.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="encoder">The encoder.</param>
	/// <param name="encoderParams">The parameters, or <see langword="null"/>.</param>
	/// <param name="ownStream"><see langword="true"/> when a multi-frame save takes ownership of the stream and closes it when the file is complete.</param>
	/// <returns><see langword="true"/> when a multi-frame save took ownership of <paramref name="stream"/>.</returns>
	private bool SaveCore(Stream stream, ImageCodecInfo encoder, EncoderParameters? encoderParams, bool ownStream = false)
	{
		bool pdf = encoder.FormatID == ImageFormat.Pdf.Guid && encoder.Clsid == ImageCodecInfo.PdfClsid;
		if (encoder.FormatID != ImageFormat.Webp.Guid && !pdf && Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.Clsid == encoder.Clsid) == null)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, nameof(encoder));
		}

		long? flag = encoderParams?.Find(Imaging.Encoder.SaveFlag)?.GetInteger();
		if (flag == (long)EncoderValue.MultiFrame
			&& (encoder.FormatID == ImageFormat.Tiff.Guid || encoder.FormatID == ImageFormat.Gif.Guid || pdf
				|| (encoder.FormatID == ImageFormat.Png.Guid && this.properties.Exists(p => p.Id == PropertyTags.FrameDelay))))
		{
			// GDI+ starts a multi-frame file: SaveAdd adds frames, Flush (or LastFrame) writes it. A file name keeps its
			// file open until then. A PDF file adds a page per image, like the pages of a TIFF file. A PNG file becomes an
			// animation (beyond GDI+) only when the image has frame delays: without them it is written now, as in GDI+.
			this.saveSession?.Abandon();
			this.saveSession = new MultiFrameSaveSession(stream, ownStream, encoder, encoderParams, this.properties);
			this.saveSession.Add(this);
			return ownStream;
		}

		if (pdf)
		{
			// Every page of a multi-page TIFF; metafiles and SVG images by their raster for now (docs/pdf/PLAN.md).
			Pdf.Writing.PdfImageEncoder.Encode(Pdf.Writing.PdfImageEncoder.CreatePages(this, allPages: true), stream, encoderParams);
			return false;
		}

		PixelBuffer pixels = this.Raster;

		if (this.frames is { Count: > 1 } animation
			&& ((encoder.FormatID == ImageFormat.Webp.Guid && this.rawFormat == ImageFormat.Webp.Guid)
				|| (encoder.FormatID == ImageFormat.Gif.Guid && this.rawFormat == RawFormats.Gif)
				|| (encoder.FormatID == ImageFormat.Png.Guid && this.rawFormat == RawFormats.Png)))
		{
			// An animation saved in its own format keeps its frames (WebP as SDM did before; GIF: GDI+ parity
			// unverified, see the codecs/gif-anim-resave corpus case). The active frame is written as it is now.
			List<PixelBuffer> all = new(animation.Count);
			for (int i = 0; i < animation.Count; i++)
			{
				all.Add(i == this.activeFrameIndex ? pixels : DecodeFrame(animation, i));
			}

			if (encoder.FormatID == ImageFormat.Webp.Guid)
			{
				ImageCodecs.EncodeWebPAnimation(all, this.properties, stream, this.lossless, (animation as BufferFrameProvider)?.DelaysMilliseconds);
			}
			else
			{
				ImageCodecs.EncodeMultiFrame(all, this.properties, stream, encoder, encoderParams);
			}

			return false;
		}

		ImageCodecs.Encode(pixels, this.properties, stream, encoder, encoderParams, this.lossless && this.rawFormat == ImageFormat.Webp.Guid);
		return false;
	}

	/// <summary>
	/// Called once when the image is disposed or finalized, before its resources are released (a metafile that is being
	/// recorded completes its recording).
	/// </summary>
	/// <param name="disposing"><see langword="true"/> from <see cref="Dispose()"/>, <see langword="false"/> from the finalizer.</param>
	private protected virtual void OnDisposing(bool disposing)
	{
	}

	/// <summary>Releases the resources of this <see cref="Image"/>.</summary>
	/// <param name="disposing"><see langword="true"/> from <see cref="Dispose()"/>, <see langword="false"/> from the finalizer.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (!this.isDisposed)
		{
			this.OnDisposing(disposing);
			bool drawnOn = this.graphicsCount > 0;
			if (disposing)
			{
				this.gdipImage?.Dispose();
				this.gdipImage = null;

				// the pixel memory of a disposed bitmap is reused by the next bitmap of the same size, unless a
				// Graphics still draws into it (GDI+ allows that).
				if (!drawnOn)
				{
					this.raster?.Release();
				}

				this.reduced?.Pixels.Release();
			}

			if (!drawnOn)
			{
				this.raster = null;
			}

			// Only an explicit Dispose gives the file bytes back (finalizers never pool memory; a finalized image may
			// also be one whose constructor failed, without its lock object).
			if (disposing)
			{
				lock (this.syncLock)
				{
					this.deferred?.Release();
					this.deferred = null;
				}
			}

			this.deferred = null;

			this.reduced = null;

			this.frames = null;
			if (disposing)
			{
				this.saveSession?.Abandon();
			}

			this.saveSession = null;
		}

		this.isDisposed = true;
	}

	/// <summary>The last reduced decode of a JPEG not decoded at full size (see <see cref="GetReducedRaster"/>).</summary>
	/// <param name="Scale">The scale denominator.</param>
	/// <param name="Pixels">The reduced pixels.</param>
	private sealed record ReducedRaster(int Scale, PixelBuffer Pixels);

	/// <summary>The state of a multi-frame save between <c>Save</c> and the final <c>SaveAdd</c>.</summary>
	private sealed class MultiFrameSaveSession
	{
		private readonly Stream stream;
		private readonly bool ownStream;
		private readonly ImageCodecInfo codec;
		private readonly EncoderParameters? parameters;
		private readonly IReadOnlyList<PropertyEntry> properties;

		/// <summary>Initializes a new instance of the <see cref="MultiFrameSaveSession"/> class.</summary>
		/// <param name="stream">The output.</param>
		/// <param name="ownStream"><see langword="true"/> to close the stream when the session ends (a file opened by <c>Save</c>).</param>
		/// <param name="codec">The encoder.</param>
		/// <param name="parameters">The parameters of the first <c>Save</c>.</param>
		/// <param name="properties">The property items of the first image (frame delays, loop count).</param>
		public MultiFrameSaveSession(Stream stream, bool ownStream, ImageCodecInfo codec, EncoderParameters? parameters, IReadOnlyList<PropertyEntry> properties)
		{
			this.stream = stream;
			this.ownStream = ownStream;
			this.codec = codec;
			this.parameters = parameters;
			this.properties = properties.ToArray();
		}

		/// <summary>Gets the frames added so far (TIFF, GIF).</summary>
		public List<PixelBuffer> Frames { get; } = new();

		/// <summary>Gets the pages added so far (PDF).</summary>
		public List<Pdf.Writing.PdfPageSource> Pages { get; } = new();

		/// <summary>Adds the active frame of an image: its pixels, or the page it makes in a PDF file.</summary>
		/// <param name="image">The image.</param>
		public void Add(Image image)
		{
			if (this.codec.FormatID == ImageFormat.Pdf.Guid)
			{
				this.Pages.AddRange(Pdf.Writing.PdfImageEncoder.CreatePages(image, allPages: false));
			}
			else
			{
				this.Frames.Add(image.Raster.Clone());
			}
		}

		/// <summary>Writes the file and closes the stream it owns.</summary>
		public void Complete()
		{
			try
			{
				if (this.codec.FormatID == ImageFormat.Pdf.Guid)
				{
					Pdf.Writing.PdfImageEncoder.Encode(this.Pages, this.stream, this.parameters);
				}
				else
				{
					ImageCodecs.EncodeMultiFrame(this.Frames, this.properties, this.stream, this.codec, this.parameters, saveAdd: true);
				}
			}
			finally
			{
				this.Abandon();
			}
		}

		/// <summary>Ends the session without writing (the image is disposed or a new multi-frame save starts).</summary>
		public void Abandon()
		{
			this.Frames.Clear();
			this.Pages.Clear();
			if (this.ownStream)
			{
				this.stream.Dispose();
			}
		}
	}
}
