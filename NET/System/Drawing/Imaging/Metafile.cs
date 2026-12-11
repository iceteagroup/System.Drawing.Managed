// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics.CodeAnalysis;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Recording;

namespace System.Drawing.Imaging;

/// <summary>
/// Defines a graphic metafile. A metafile contains records that describe a sequence of graphics operations that can be
/// recorded (constructed) and played back (displayed). This class is not inheritable.
/// </summary>
/// <remarks>
/// <para>
/// System.Drawing.Managed plays Windows Metafiles (WMF, placeable or not) and enhanced metafiles (EMF, EMF+ only and
/// EMF+ dual) with managed players. The metafile has no
/// raster backing store: <see cref="Graphics.DrawImage(Image, RectangleF)"/> and the other DrawImage overloads play
/// its records as vectors, mapped to the destination under the world transformation and clip. The operations that
/// need pixels (<see cref="Image.Save(Stream, ImageFormat)"/>, <c>new Bitmap(metafile)</c>,
/// <see cref="TextureBrush"/>, <see cref="Image.Palette"/>, DrawImage with <see cref="ImageAttributes"/>) use a raster
/// of <see cref="Image.Width"/> x <see cref="Image.Height"/> pixels created on first use, cached and released by
/// <see cref="Image.Dispose()"/>.
/// </para>
/// <para>
/// Like GDI+, the resolution of a WMF is its logical units per inch (the <c>Inch</c> field of the placeable header,
/// 1440 for a metafile without one), so the width and height in pixels are the frame in logical units. The resolution
/// of an EMF is the one of its reference device, and its width and height are its frame (in 0.01 mm) in pixels of
/// that device. A WMF that embeds an EMF (META_ESCAPE_ENHANCED_METAFILE) plays the EMF instead of its WMF records,
/// as GDI+ does.
/// </para>
/// <para>
/// <see cref="Graphics.EnumerateMetafile(Metafile, PointF, Graphics.EnumerateMetafileProc)"/> reports the records
/// and <see cref="PlayRecord"/> plays them, with the same players.
/// </para>
/// <para>
/// Recording: the constructors that take a reference device context create a metafile that
/// <see cref="Graphics.FromImage(Image)"/> records into (once). Every drawing, clipping, transformation, state and
/// rendering-setting call of that <see cref="Graphics"/> is written as EMF+ records ([MS-EMFPLUS]) in an enhanced
/// metafile. The reference device is a 96 dpi video display of 1920 x 1440 pixels (508 x 381 mm) whatever the device
/// context handle (a handle cannot be queried off Windows), so <see cref="Graphics.DpiX"/> is 96 and
/// <see cref="GraphicsUnit.Display"/> is a pixel. <see cref="EmfType.EmfPlusOnly"/> writes the EMF+ records only;
/// <see cref="EmfType.EmfPlusDual"/> (the GDI+ default) also writes their GDI equivalent ([MS-EMF] records that GDI's
/// PlayEnhMetaFile plays) and <see cref="EmfType.EmfOnly"/> the GDI records only. The GDI records draw shapes, pens and
/// text as filled outlines in device pixels, without antialiasing; a drawing with translucent colours is an
/// alpha-blended raster. The frame is the picture frame in <see cref="MetafileFrameUnit"/>; when it is empty, the
/// bounds of the drawing are used.
/// </para>
/// <para>
/// As in GDI+, the metafile is completed when the recording <see cref="Graphics"/> is disposed (or when the metafile
/// is disposed first): only then is the file or stream written (a file is created by the constructor), and only then
/// can the metafile be drawn, saved, enumerated or queried for its header, like a metafile loaded from a file. A
/// metafile loaded from a file or stream cannot be recorded into: <see cref="Graphics.FromImage(Image)"/> throws
/// <see cref="OutOfMemoryException"/>, as GDI+ does.
/// </para>
/// <para>
/// Metafile handles and serialization are not supported: those constructors throw
/// <see cref="PlatformNotSupportedException"/>.
/// </para>
/// </remarks>
public sealed class Metafile : Image
{
	/// <summary>The maximum size in bytes of a metafile that is loaded.</summary>
	internal const int MaxDataLength = 256 * 1024 * 1024;

	/// <summary>The maximum number of pixels of a raster created from a metafile (256 MB at 32 bits per pixel).</summary>
	internal const long MaxRasterPixels = 1L << 26;

	private const string HandlesNotSupported
		= "Metafile handles are not supported by System.Drawing.Managed on this platform.";

	/// <summary>
	/// A test hook that replaces <see cref="WmfPlayer.Play"/> on the current thread. <see langword="null"/> in production.
	/// </summary>
	[ThreadStatic]
	private static WmfPlayHandler? testPlayer;

	private readonly WmfHeader? wmfHeader;
	private readonly int nestingDepth;
	private byte[] data;
	private EmfHeader? emfHeader;
	private MetafileRecording? recording;
	private (byte[] Data, EmfHeader Header)? embeddedEmf;
	private bool embeddedEmfSearched;

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class from the specified file name.
	/// </summary>
	/// <param name="filename">A <see cref="string"/> that represents the file name from which to create the new <see cref="Metafile"/>.</param>
	public Metafile(string filename)
		: this(ReadMetafileFile(filename))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class from the specified data stream.
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> from which to create the new <see cref="Metafile"/>.</param>
	public Metafile(Stream stream)
		: this(ReadMetafileStream(stream))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class from the specified handle and a
	/// <see cref="WmfPlaceableFileHeader"/>. Not supported: throws <see cref="PlatformNotSupportedException"/>.
	/// </summary>
	/// <param name="hmetafile">A Windows handle to a <see cref="Metafile"/>.</param>
	/// <param name="wmfHeader">A <see cref="WmfPlaceableFileHeader"/>.</param>
	public Metafile(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader)
		: this(hmetafile, wmfHeader, false)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class from the specified handle and a
	/// <see cref="WmfPlaceableFileHeader"/>. Not supported: throws <see cref="PlatformNotSupportedException"/>.
	/// </summary>
	/// <param name="hmetafile">A Windows handle to a <see cref="Metafile"/>.</param>
	/// <param name="wmfHeader">A <see cref="WmfPlaceableFileHeader"/>.</param>
	/// <param name="deleteWmf"><see langword="true"/> to delete the handle to the new <see cref="Metafile"/> when the <see cref="Metafile"/> is deleted.</param>
	public Metafile(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader, bool deleteWmf)
		: this(ThrowHandles())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class from the specified handle.
	/// Not supported: throws <see cref="PlatformNotSupportedException"/>.
	/// </summary>
	/// <param name="henhmetafile">A handle to an enhanced metafile.</param>
	/// <param name="deleteEmf"><see langword="true"/> to delete the enhanced metafile handle when the <see cref="Metafile"/> is deleted.</param>
	public Metafile(IntPtr henhmetafile, bool deleteEmf)
		: this(ThrowHandles())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="emfType">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(IntPtr referenceHdc, EmfType emfType)
		: this(MetafileRecording.Create(null, null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, emfType, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="emfType">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="description">A <see cref="string"/> that contains a descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(IntPtr referenceHdc, EmfType emfType, string? description)
		: this(MetafileRecording.Create(null, null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, emfType, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	public Metafile(IntPtr referenceHdc, RectangleF frameRect)
		: this(MetafileRecording.Create(null, null, referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
		: this(MetafileRecording.Create(null, null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
		: this(MetafileRecording.Create(null, null, referenceHdc, frameRect, frameUnit, type, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="description">A <see cref="string"/> that contains a descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
		: this(MetafileRecording.Create(null, null, referenceHdc, frameRect, frameUnit, type, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	public Metafile(IntPtr referenceHdc, Rectangle frameRect)
		: this(MetafileRecording.Create(null, null, referenceHdc, (RectangleF)frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
		: this(MetafileRecording.Create(null, null, referenceHdc, (RectangleF)frameRect, frameUnit, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
		: this(MetafileRecording.Create(null, null, referenceHdc, (RectangleF)frameRect, frameUnit, type, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="desc">A <see cref="string"/> that contains a descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? desc)
		: this(MetafileRecording.Create(null, null, referenceHdc, (RectangleF)frameRect, frameUnit, type, desc))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	public Metafile(string fileName, IntPtr referenceHdc)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, EmfType type)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="description">A descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, EmfType type, string? description)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, type, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="desc">A descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, string? desc)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, desc))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="description">A descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, frameRect, frameUnit, type, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, (RectangleF)frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, (RectangleF)frameRect, frameUnit, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, (RectangleF)frameRect, frameUnit, type, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="description">A descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, string? description)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, (RectangleF)frameRect, frameUnit, EmfType.EmfPlusDual, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="fileName">The file name of the new <see cref="Metafile"/>.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="description">A descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(string fileName, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
		: this(MetafileRecording.Create(fileName ?? throw new ArgumentNullException(nameof(fileName)), null, referenceHdc, (RectangleF)frameRect, frameUnit, type, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	public Metafile(Stream stream, IntPtr referenceHdc)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, EmfType type)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="description">A descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, EmfType type, string? description)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, RectangleF.Empty, MetafileFrameUnit.GdiCompatible, type, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, type, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="description">A descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, frameRect, frameUnit, type, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, (RectangleF)frameRect, MetafileFrameUnit.GdiCompatible, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, (RectangleF)frameRect, frameUnit, EmfType.EmfPlusDual, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, (RectangleF)frameRect, frameUnit, type, null))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording (see the remarks of the class).
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> to record to.</param>
	/// <param name="referenceHdc">The handle to a device context.</param>
	/// <param name="frameRect">The rectangle that bounds the new <see cref="Metafile"/>.</param>
	/// <param name="frameUnit">The unit of measure for <paramref name="frameRect"/>.</param>
	/// <param name="type">An <see cref="EmfType"/> that specifies the format of the <see cref="Metafile"/>.</param>
	/// <param name="description">A descriptive name for the new <see cref="Metafile"/>.</param>
	public Metafile(Stream stream, IntPtr referenceHdc, Rectangle frameRect, MetafileFrameUnit frameUnit, EmfType type, string? description)
		: this(MetafileRecording.Create(null, stream ?? throw new ArgumentNullException(nameof(stream)), referenceHdc, (RectangleF)frameRect, frameUnit, type, description))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class from the bytes of a WMF or an EMF.
	/// </summary>
	/// <param name="data">The bytes of the metafile. The array is kept, not copied.</param>
	/// <exception cref="ArgumentException">The data is not a valid metafile.</exception>
	internal Metafile(byte[] data)
		: this(data, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class from the bytes of a WMF or an EMF nested in
	/// another metafile (an EMF+ image object).
	/// </summary>
	/// <param name="data">The bytes of the metafile. The array is kept, not copied.</param>
	/// <param name="nestingDepth">The number of metafiles this one is nested in; playback stops at a limit.</param>
	/// <exception cref="ArgumentException">The data is not a valid metafile.</exception>
	internal Metafile(byte[] data, int nestingDepth)
		: base()
	{
		try
		{
			if (WmfHeader.TryRead(data, out WmfHeader? wmf) && wmf is not null)
			{
				this.wmfHeader = wmf;
			}
			else if (EmfHeader.TryRead(data, out EmfHeader? emf) && emf is not null)
			{
				this.emfHeader = emf;
			}
		}
		catch (ArgumentException e)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, e);
		}

		if (this.wmfHeader is null && this.emfHeader is null)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, new ArgumentException("The data is not a metafile."));
		}

		this.data = data;
		this.nestingDepth = nestingDepth;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Metafile"/> class for recording.
	/// </summary>
	/// <param name="recording">The recording state.</param>
	private Metafile(MetafileRecording recording)
		: base()
	{
		this.recording = recording;
		this.data = [];
	}

	/// <summary>The signature of <see cref="WmfPlayer.Play"/>.</summary>
	/// <param name="data">The bytes of the metafile.</param>
	/// <param name="header">The header of the metafile.</param>
	/// <param name="graphics">The target graphics.</param>
	/// <param name="destination">The destination of the frame, in world coordinates.</param>
	internal delegate void WmfPlayHandler(ReadOnlySpan<byte> data, WmfHeader header, Graphics graphics, RectangleF destination);

	/// <summary>
	/// Gets or sets a test hook that replaces <see cref="WmfPlayer.Play"/> on the current thread.
	/// <see langword="null"/> in production.
	/// </summary>
	internal static WmfPlayHandler? TestPlayer
	{
		get => testPlayer;
		set => testPlayer = value;
	}

	/// <summary>Gets the bytes of the metafile.</summary>
	/// <exception cref="ArgumentException">The metafile is being recorded.</exception>
	internal ReadOnlySpan<byte> Data => this.CompletedData;

	/// <summary>Gets the array that holds the bytes of the metafile; it must not be modified.</summary>
	/// <exception cref="ArgumentException">The metafile is being recorded.</exception>
	internal byte[] Bytes => this.CompletedData;

	/// <summary>Gets a value indicating whether the metafile is being recorded (its Graphics was not disposed yet).</summary>
	internal bool IsRecording => this.recording is not null;

	/// <summary>Gets the Windows device context of the reference device of the recording, or zero.</summary>
	internal IntPtr RecordingReferenceHdc => this.recording?.ReferenceHdc ?? IntPtr.Zero;

	/// <summary>Gets the bytes of a metafile that is not being recorded.</summary>
	private byte[] CompletedData
		=> this.recording is null ? this.data : throw new ArgumentException("Parameter is not valid.", new InvalidOperationException("The metafile is being recorded: dispose its Graphics first."));

	/// <summary>Gets the parsed WMF header.</summary>
	/// <exception cref="InvalidOperationException">The metafile is an EMF.</exception>
	internal WmfHeader Header => this.wmfHeader ?? throw new InvalidOperationException("The metafile is not a WMF.");

	/// <summary>Gets the parsed EMF header, or <see langword="null"/> for a WMF.</summary>
	internal EmfHeader? EnhancedHeader => this.emfHeader;

	/// <summary>Gets the number of metafiles this one is nested in.</summary>
	internal int NestingDepth => this.nestingDepth;

	/// <summary>
	/// Gets or sets the report of the playback this metafile is nested in (an EMF+ image object): its playbacks share
	/// the record budget of that playback, so nested metafiles cannot multiply the work. <see langword="null"/> for a
	/// metafile that is not nested.
	/// </summary>
	internal EmfPlaybackReport? ParentReport { get; set; }

	/// <inheritdoc/>
	private protected override int WidthCore => this.recording?.ProvisionalBounds.Width ?? this.emfHeader?.Bounds.Width ?? this.wmfHeader!.Bounds.Width;

	/// <inheritdoc/>
	private protected override int HeightCore => this.recording?.ProvisionalBounds.Height ?? this.emfHeader?.Bounds.Height ?? this.wmfHeader!.Bounds.Height;

	/// <inheritdoc/>
	private protected override float HorizontalResolutionCore => this.recording is { } r ? r.Device.DpiX : this.emfHeader?.DpiX ?? this.wmfHeader!.UnitsPerInch;

	/// <inheritdoc/>
	private protected override float VerticalResolutionCore => this.recording is { } r ? r.Device.DpiY : this.emfHeader?.DpiY ?? this.wmfHeader!.UnitsPerInch;

	/// <summary>Gets the size in 0.01 millimeter units, as GDI+ reports it for a metafile.</summary>
	private protected override SizeF PhysicalDimensionCore
		=> this.recording is { } r
			? new(r.ProvisionalBounds.Width * 2540F / r.Device.DpiX, r.ProvisionalBounds.Height * 2540F / r.Device.DpiY)
			: this.emfHeader is EmfHeader emf
			? EmfPhysicalDimension(emf)
			: new(
				this.wmfHeader!.Bounds.Width * 2540F / this.wmfHeader.UnitsPerInch,
				this.wmfHeader.Bounds.Height * 2540F / this.wmfHeader.UnitsPerInch);

	/// <inheritdoc/>
	private protected override ImageFormat RawFormatCore => this.emfHeader is null && this.recording is null ? ImageFormat.Wmf : ImageFormat.Emf;

	/// <inheritdoc/>
	private protected override PixelFormat PixelFormatCore => PixelFormat.Format32bppRgb;

	/// <summary>
	/// Gets the flags of a metafile: scalable, with transparent parts (only what is drawn is opaque), read-only.
	/// </summary>
	private protected override int FlagsCore
		=> (int)(ImageFlags.Scalable | ImageFlags.HasAlpha | ImageFlags.ReadOnly);

	/// <inheritdoc/>
	private protected override int FrameCountCore => 1;

	/// <summary>
	/// Returns the <see cref="MetafileHeader"/> associated with the specified file.
	/// </summary>
	/// <param name="fileName">A <see cref="string"/> containing the name of the <see cref="Metafile"/> for which a header is retrieved.</param>
	/// <returns>The <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</returns>
	public static MetafileHeader GetMetafileHeader(string fileName)
	{
		using Metafile metafile = new(fileName);
		return metafile.GetMetafileHeader();
	}

	/// <summary>
	/// Returns the <see cref="MetafileHeader"/> associated with the specified stream.
	/// </summary>
	/// <param name="stream">A <see cref="Stream"/> containing the <see cref="Metafile"/> for which a header is retrieved.</param>
	/// <returns>The <see cref="MetafileHeader"/> associated with the specified <see cref="Metafile"/>.</returns>
	public static MetafileHeader GetMetafileHeader(Stream stream)
	{
		using Metafile metafile = new(stream);
		return metafile.GetMetafileHeader();
	}

	/// <summary>
	/// Returns the <see cref="MetafileHeader"/> associated with the specified metafile handle.
	/// Not supported: throws <see cref="PlatformNotSupportedException"/>.
	/// </summary>
	/// <param name="henhmetafile">The handle to the enhanced <see cref="Metafile"/> for which a header is returned.</param>
	/// <returns>Does not return.</returns>
	public static MetafileHeader GetMetafileHeader(IntPtr henhmetafile)
		=> throw new PlatformNotSupportedException(HandlesNotSupported);

	/// <summary>
	/// Returns the <see cref="MetafileHeader"/> associated with the specified metafile handle.
	/// Not supported: throws <see cref="PlatformNotSupportedException"/>.
	/// </summary>
	/// <param name="hmetafile">The handle to the <see cref="Metafile"/> for which to return a header.</param>
	/// <param name="wmfHeader">A <see cref="WmfPlaceableFileHeader"/>.</param>
	/// <returns>Does not return.</returns>
	public static MetafileHeader GetMetafileHeader(IntPtr hmetafile, WmfPlaceableFileHeader wmfHeader)
		=> throw new PlatformNotSupportedException(HandlesNotSupported);

	/// <summary>
	/// Returns the <see cref="MetafileHeader"/> associated with this <see cref="Metafile"/>.
	/// </summary>
	/// <returns>The <see cref="MetafileHeader"/> associated with this <see cref="Metafile"/>.</returns>
	public MetafileHeader GetMetafileHeader()
	{
		if (this.recording is { } r)
		{
			// GDI+ parity: unverified (the header of a metafile that is being recorded).
			return new MetafileHeader(MetafileType.EmfPlusOnly, r.ProvisionalBounds, r.Device.DpiX, r.Device.DpiY, 0, unchecked((int)EmfPlusObjectWriter.GraphicsVersion), null)
			{
				EmfPlusHeaderSize = 28,
				LogicalDpiX = (int)MathF.Round(r.Device.DpiX),
				LogicalDpiY = (int)MathF.Round(r.Device.DpiY),
				IsDisplayDevice = r.Device.IsDisplay,
			};
		}

		if (this.emfHeader is EmfHeader emf)
		{
			return new MetafileHeader(
				emf.Type,
				emf.Bounds,
				emf.DpiX,
				emf.DpiY,
				(int)Math.Min(int.MaxValue, emf.Bytes),
				emf.IsEmfPlus ? emf.PlusVersion : emf.Version,
				null)
			{
				EmfPlusHeaderSize = emf.PlusHeaderSize,
				LogicalDpiX = emf.LogicalDpiX,
				LogicalDpiY = emf.LogicalDpiY,
				IsDisplayDevice = emf.IsVideoDisplay,
			};
		}

		WmfHeader h = this.wmfHeader!;
		MetaHeader meta = new()
		{
			Type = h.MetafileType,
			HeaderSize = h.HeaderSizeWords,
			Version = h.Version,
			Size = unchecked((int)h.SizeWords),
			NoObjects = unchecked((short)h.NumberOfObjects),
			MaxRecord = unchecked((int)h.MaxRecord),
			NoParameters = unchecked((short)h.NumberOfMembers),
		};

		return new MetafileHeader(
			h.IsPlaceable ? MetafileType.WmfPlaceable : MetafileType.Wmf,
			h.Bounds,
			h.UnitsPerInch,
			h.UnitsPerInch,
			(int)Math.Min(int.MaxValue, (long)h.SizeWords * 2),
			h.Version,
			meta);
	}

	/// <summary>
	/// Returns a Windows handle to an enhanced <see cref="Metafile"/>. Not supported: throws
	/// <see cref="PlatformNotSupportedException"/>.
	/// </summary>
	/// <returns>Does not return.</returns>
	public IntPtr GetHenhmetafile()
		=> throw new PlatformNotSupportedException(HandlesNotSupported);

	/// <summary>
	/// Plays an individual metafile record into the <see cref="Graphics"/> that is enumerating this metafile.
	/// </summary>
	/// <param name="recordType">Element of the <see cref="EmfPlusRecordType"/> that specifies the type of metafile record being played.</param>
	/// <param name="flags">A set of flags that specify attributes of the record.</param>
	/// <param name="dataSize">The number of bytes in the record data.</param>
	/// <param name="data">An array of bytes that contains the record data.</param>
	/// <remarks>
	/// Call it from the <see cref="Graphics.EnumerateMetafileProc"/> callback of
	/// <see cref="Graphics.EnumerateMetafile(Metafile, PointF, Graphics.EnumerateMetafileProc)"/> on this metafile: the
	/// record is played with the state (objects, device context, transforms, EMF+ state) of that enumeration, so
	/// records can be skipped or changed before they are played. Only the first <paramref name="dataSize"/> bytes of
	/// <paramref name="data"/> are read. A malformed record stops the playback of the enumeration, as it stops
	/// <see cref="Graphics.DrawImage(Image, RectangleF)"/>.
	/// </remarks>
	/// <exception cref="ArgumentException">
	/// <paramref name="dataSize"/> is negative or larger than <paramref name="data"/>, or the metafile is not being
	/// enumerated on this thread.
	/// </exception>
	public void PlayRecord(EmfPlusRecordType recordType, int flags, int dataSize, byte[] data)
	{
		if (dataSize < 0 || (dataSize > 0 && (data is null || dataSize > data.Length)))
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, nameof(dataSize));
		}

		// GDI+ plays a record only through the enumeration that reported it: called outside an enumeration it fails
		// with InvalidParameter, an ArgumentException (real GDI+ 10.0.26100, corpus case
		// metafiles/playrecord-outside-enumeration, EMF, EMF+ and null data alike).
		MetafileEnumeration enumeration = MetafileEnumeration.Find(this)
			?? throw new ArgumentException(ImageCodecs.InvalidParameter);
		enumeration.Play((int)recordType, flags, dataSize == 0 ? default : data.AsSpan(0, dataSize));
	}

	/// <summary>
	/// Plays the metafile so that its frame maps onto <paramref name="destination"/> of <paramref name="graphics"/>.
	/// </summary>
	/// <param name="graphics">The target graphics.</param>
	/// <param name="destination">The destination of the frame, in world coordinates.</param>
	internal void Play(Graphics graphics, RectangleF destination)
	{
		_ = this.CompletedData;
		if (this.emfHeader is EmfHeader emf)
		{
			EmfPlayer.Play(this.data, emf, graphics, destination, this.nestingDepth, this.ParentReport);
			return;
		}

		WmfPlayHandler? player = testPlayer;
		if (player is not null)
		{
			player(this.data, this.wmfHeader!, graphics, destination);
		}
		else if (this.GetEmbeddedEmf() is (byte[] embedded, EmfHeader embeddedHeader))
		{
			// GDI+ plays the EMF a WMF embeds (META_ESCAPE_ENHANCED_METAFILE) instead of its WMF records.
			EmfPlayer.Play(embedded, embeddedHeader, graphics, destination, this.nestingDepth, this.ParentReport);
		}
		else
		{
			WmfPlayer.Play(this.data, this.wmfHeader!, graphics, destination, this.ParentReport);
		}
	}

	/// <summary>Returns the valid EMF a WMF embeds, reassembled once per instance, or <see langword="null"/>.</summary>
	/// <returns>The EMF bytes and header.</returns>
	internal (byte[] Data, EmfHeader Header)? GetEmbeddedEmf()
	{
		if (!this.embeddedEmfSearched && this.wmfHeader is WmfHeader wmf)
		{
			this.embeddedEmfSearched = true;
			try
			{
				byte[]? bytes = WmfPlayer.GetEmbeddedEmf(this.data, wmf.RecordsOffset);
				if (bytes is not null && EmfHeader.TryRead(bytes, out EmfHeader? header) && header is not null)
				{
					this.embeddedEmf = (bytes, header);
				}
			}
			catch (ArgumentException)
			{
				// A malformed embedded EMF: the WMF records are played.
			}
		}

		return this.embeddedEmf;
	}

	/// <summary>
	/// Plays the metafile into a new transparent 32-bit ARGB raster of the specified size.
	/// </summary>
	/// <param name="width">The width of the raster, in pixels.</param>
	/// <param name="height">The height of the raster, in pixels.</param>
	/// <returns>The new raster, owned by the caller.</returns>
	/// <exception cref="ArgumentException">The size is not positive or exceeds <see cref="MaxRasterPixels"/>.</exception>
	internal PixelBuffer Rasterize(int width, int height)
	{
		if (width <= 0 || height <= 0 || (long)width * height > MaxRasterPixels)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter);
		}

		PixelBuffer raster = new(width, height, PixelLayout.Format32bppArgb);

		// a wrapper over the raster: it is not disposed (that would return the pixel memory to the pool) and its
		// finalizer is suppressed, so the raster stays the caller's.
		Bitmap target = new(raster);
		GC.SuppressFinalize(target);
		using (Graphics graphics = Graphics.FromImage(target))
		{
			this.Play(graphics, new RectangleF(0, 0, width, height));
		}

		return raster;
	}

	/// <summary>Creates the cached raster of <see cref="Image.Width"/> x <see cref="Image.Height"/> pixels.</summary>
	/// <returns>The raster.</returns>
	private protected override PixelBuffer CreateRaster()
		=> this.Rasterize(this.Width, this.Height);

	/// <summary>Returns a copy of this metafile, as GDI+ does.</summary>
	/// <returns>The new <see cref="Metafile"/>.</returns>
	private protected override Image CloneCore() => new Metafile(this.CompletedData, this.nestingDepth) { ParentReport = this.ParentReport };

	/// <summary>Completes a recording that is still open when the metafile is disposed.</summary>
	/// <param name="disposing">Whether the metafile is disposed (not finalized).</param>
	private protected override void OnDisposing(bool disposing)
	{
		if (this.recording is { } r)
		{
			if (disposing)
			{
				this.CompleteRecording();
			}
			else
			{
				r.Abandon();
			}
		}
	}

	/// <summary>
	/// Creates an in-memory metafile for recording against a reference device other than the 96 dpi display (a printer,
	/// or the raster page of a printing backend): the recording graphics has the resolution of the device.
	/// </summary>
	/// <param name="frameRect">The frame.</param>
	/// <param name="frameUnit">The unit of the frame.</param>
	/// <param name="type">The EmfType.</param>
	/// <param name="device">The reference device.</param>
	/// <returns>The metafile.</returns>
	internal static Metafile CreateRecording(RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, MetafileReferenceDevice device)
		=> CreateRecording(frameRect, frameUnit, type, device, false);

	/// <summary>
	/// Creates an in-memory metafile for recording against a reference device, for a printed page or not.
	/// </summary>
	/// <param name="frameRect">The frame.</param>
	/// <param name="frameUnit">The unit of the frame.</param>
	/// <param name="type">The EmfType.</param>
	/// <param name="device">The reference device.</param>
	/// <param name="whitePage">Whether the drawing lands on white paper (the GDI records of a printed page).</param>
	/// <returns>The metafile.</returns>
	internal static Metafile CreateRecording(RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, MetafileReferenceDevice device, bool whitePage)
		=> CreateRecording(frameRect, frameUnit, type, device, whitePage, IntPtr.Zero);

	/// <summary>
	/// Creates an in-memory metafile for recording against a reference device and its Windows device context.
	/// </summary>
	/// <param name="frameRect">The frame.</param>
	/// <param name="frameUnit">The unit of the frame.</param>
	/// <param name="type">The EmfType.</param>
	/// <param name="device">The reference device.</param>
	/// <param name="whitePage">Whether the drawing lands on white paper (the GDI records of a printed page).</param>
	/// <param name="referenceHdc">The device context of the reference device (a printer), or zero: the device context
	/// of <see cref="Graphics.GetHdc"/> records against it.</param>
	/// <returns>The metafile.</returns>
	internal static Metafile CreateRecording(RectangleF frameRect, MetafileFrameUnit frameUnit, EmfType type, MetafileReferenceDevice device, bool whitePage, IntPtr referenceHdc)
	{
		MetafileRecording recording = MetafileRecording.Create(null, null, IntPtr.Zero, frameRect, frameUnit, type, null, device);
		recording.WhitePage = whitePage;
		recording.ReferenceHdc = referenceHdc;
		return new(recording);
	}

	/// <summary>
	/// Starts the recording graphics of a metafile created for recording: returns the recorder and the drawing surface,
	/// or <see langword="false"/> for a metafile that cannot be recorded into (loaded, completed, or already recorded
	/// by a graphics).
	/// </summary>
	/// <param name="recorder">Receives the recorder.</param>
	/// <param name="surface">Receives the drawing surface in reference device pixels.</param>
	/// <returns><see langword="true"/> when a recording graphics can be created.</returns>
	internal bool TryStartRecording([NotNullWhen(true)] out MetafileRecorder? recorder, out RectangleF surface)
	{
		recorder = null;
		surface = default;
		if (this.recording is not { GraphicsCreated: false } r)
		{
			return false;
		}

		r.GraphicsCreated = true;
		recorder = r.Recorder = r.CreateRecorder();
		surface = r.Surface;
		return true;
	}

	/// <summary>
	/// Ends the recording (the recording graphics is disposed, or the metafile): assembles the metafile, writes the file
	/// or stream, and makes this metafile a complete one. Does nothing when the metafile is not being recorded.
	/// </summary>
	internal void CompleteRecording()
	{
		if (this.recording is not { } r)
		{
			return;
		}

		byte[] bytes = r.Assemble();
		EmfHeader.TryRead(bytes, out EmfHeader? header);
		this.data = bytes;
		this.emfHeader = header;
		this.recording = null;
		r.Write(bytes);
	}

	/// <summary>GDI+ does not rotate or flip metafiles: the status NotImplemented is reported.</summary>
	/// <param name="rotateFlipType">The rotation and flip.</param>
	private protected override void RotateFlipCore(RotateFlipType rotateFlipType)
		=> throw new NotImplementedException("Not implemented.");

	/// <summary>
	/// Returns the physical size of an enhanced metafile in 0.01 mm: its inclusive frame, so the frame plus one pixel of
	/// the reference device (GDI+ 10.0.26100: a Letter page recorded against "Microsoft Print to PDF", frame 21590 x 27940,
	/// reports 21594.23 x 27944.23 at 599.72 x 600.86 dpi), or its bounds when the frame is empty.
	/// </summary>
	/// <param name="emf">The header.</param>
	/// <returns>The size.</returns>
	private static SizeF EmfPhysicalDimension(EmfHeader emf)
	{
		(int left, int top, int right, int bottom) = emf.Frame;
		return right > left && bottom > top
			? new((right - (float)left) + (2540F / emf.DpiX), (bottom - (float)top) + (2540F / emf.DpiY))
			: new(emf.Bounds.Width * 2540F / emf.DpiX, emf.Bounds.Height * 2540F / emf.DpiY);
	}

	private static byte[] ReadMetafileFile(string filename)
	{
		Arguments.ThrowIfNull(filename);
		using FileStream stream = new(filename, FileMode.Open, FileAccess.Read);
		return ReadMetafileStream(stream);
	}

	/// <summary>
	/// Reads the rest of a stream, up to <see cref="MaxDataLength"/> bytes.
	/// </summary>
	/// <param name="stream">The stream.</param>
	/// <returns>The bytes.</returns>
	private static byte[] ReadMetafileStream(Stream stream)
	{
		Arguments.ThrowIfNull(stream);
		if (stream.CanSeek)
		{
			long remaining = stream.Length - stream.Position;
			if (remaining > MaxDataLength)
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter, new ArgumentException("The metafile is too large."));
			}
		}

		using MemoryStream memory = new();
		byte[] buffer = new byte[81920];
		int read;
		while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
		{
			if (memory.Length + read > MaxDataLength)
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter, new ArgumentException("The metafile is too large."));
			}

			memory.Write(buffer, 0, read);
		}

		return memory.ToArray();
	}

	private static byte[] ThrowHandles() => throw new PlatformNotSupportedException(HandlesNotSupported);
}
