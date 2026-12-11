// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;
using System.Runtime.Serialization;
using System.Text;
using System.Xml;

namespace System.Drawing.Svg;

/// <summary>
/// An <see cref="Image"/> backed by an SVG document: <see cref="Image.FromFile(string)"/> and
/// <see cref="Image.FromStream(Stream)"/> return one for SVG and gzip-compressed SVG (.svgz) data. This class is not
/// inheritable.
/// </summary>
/// <remarks>
/// <para>
/// This goes beyond GDI+, which cannot load SVG (its <c>Image.FromFile</c> throws <see cref="OutOfMemoryException"/>).
/// The format is recognized by content, never by file extension (see the SVG documentation of System.Drawing.Managed).
/// </para>
/// <para>
/// Like a <see cref="Metafile"/>, the image is vector-backed. <see cref="Graphics.DrawImage(Image, RectangleF)"/> and
/// every other DrawImage overload render the document as vectors into the destination, under the world transformation
/// and clip, so the image stays sharp at any scale; with <see cref="ImageAttributes"/> the requested part is rendered
/// at the destination resolution and the attributes apply to those pixels. The operations that need pixels
/// (<see cref="Image.Save(Stream, ImageFormat)"/> to a raster format, <c>new Bitmap(svgImage)</c>,
/// <see cref="TextureBrush"/>, <see cref="Image.Palette"/>) use a raster of <see cref="Image.Width"/> x
/// <see cref="Image.Height"/> pixels created on first use, cached and released by <see cref="Image.Dispose()"/>;
/// <c>new Bitmap(svgImage, width, height)</c> and <see cref="Image.GetThumbnailImage"/> render at the requested size.
/// </para>
/// <para>
/// The size is the intrinsic size of the document at 96 dpi (its <c>width</c> and <c>height</c>, else its
/// <c>viewBox</c>, else 300 x 150), rounded up to whole pixels. <see cref="Image.RawFormat"/> is
/// <see cref="ImageFormat.Svg"/>; saving in that format, or with <see cref="Image.Save(Stream)"/>, writes the original
/// bytes unchanged, followed by the tint instruction when <see cref="TintColor"/> is set (see
/// <see cref="TintColor"/>). The document is loaded with the safe defaults of <see cref="SvgLoadOptions"/>: no external
/// resources, no external entities, and the <see cref="SvgLimits"/> defaults. Each instance owns its document.
/// </para>
/// </remarks>
[Serializable]
public sealed class SvgImage : Image
{
	/// <summary>The largest width or height, in pixels, of an SVG image.</summary>
	internal const int MaxSize = 1 << 24;

	/// <summary>The bytes as loaded (never modified), with a tint instruction when they had one.</summary>
	private readonly byte[] data;

	private readonly SvgDocument document;
	private readonly int width;
	private readonly int height;

	/// <summary>The render options of the tint, or null without a tint (the default options).</summary>
	private SvgRenderOptions? renderOptions;
	private Color tintColor;

	/// <summary>
	/// Initializes a new instance of the <see cref="SvgImage"/> class from the specified SVG or SVGZ file.
	/// </summary>
	/// <param name="filename">The path of the file.</param>
	/// <exception cref="ArgumentException">The file is not a valid SVG document.</exception>
	public SvgImage(string filename)
		: this(ReadFile(filename))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SvgImage"/> class from the specified SVG or SVGZ file, with a tint.
	/// </summary>
	/// <param name="filename">The path of the file.</param>
	/// <param name="tintColor">The tint (see <see cref="TintColor"/>); <see cref="Color.Empty"/> keeps the tint stored in the file, if any.</param>
	/// <exception cref="ArgumentException">The file is not a valid SVG document.</exception>
	public SvgImage(string filename, Color tintColor)
		: this(ReadFile(filename), tintColor)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SvgImage"/> class from a stream with an SVG or SVGZ document,
	/// read from its current position to its end.
	/// </summary>
	/// <param name="stream">The stream.</param>
	/// <exception cref="ArgumentException">The stream does not contain a valid SVG document.</exception>
	public SvgImage(Stream stream)
		: this(ReadSvgStream(stream))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SvgImage"/> class from a stream with an SVG or SVGZ document,
	/// read from its current position to its end, with a tint.
	/// </summary>
	/// <param name="stream">The stream.</param>
	/// <param name="tintColor">The tint (see <see cref="TintColor"/>); <see cref="Color.Empty"/> keeps the tint stored in the data, if any.</param>
	/// <exception cref="ArgumentException">The stream does not contain a valid SVG document.</exception>
	public SvgImage(Stream stream, Color tintColor)
		: this(ReadSvgStream(stream), tintColor)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SvgImage"/> class from the bytes of an SVG or SVGZ document.
	/// </summary>
	/// <param name="data">The bytes, kept (not copied) and never modified.</param>
	/// <exception cref="ArgumentException">The data is not a valid SVG document.</exception>
	internal SvgImage(byte[] data)
		: this(data, Color.Empty)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SvgImage"/> class from the bytes of an SVG or SVGZ document, with a
	/// tint.
	/// </summary>
	/// <param name="data">The bytes, kept (not copied) and never modified.</param>
	/// <param name="tintColor">The tint; <see cref="Color.Empty"/> keeps the tint stored in the data, if any.</param>
	/// <exception cref="ArgumentException">The data is not a valid SVG document.</exception>
	internal SvgImage(byte[] data, Color tintColor)
		: base()
	{
		this.document = LoadDocument(data);
		(this.width, this.height) = GetPixelSize(this.document.Size);
		this.data = data;
		this.TintColor = tintColor.IsEmpty ? ReadTint(this.document) : tintColor;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SvgImage"/> class from serialized data: the SVG bytes saved by
	/// <see cref="ISerializable.GetObjectData"/> ("Data", with the tint instruction) and the tint ("TintColor", an ARGB
	/// value that takes precedence when present).
	/// </summary>
	/// <param name="info">The serialized data.</param>
	/// <param name="context">The source of the data.</param>
	private SvgImage(SerializationInfo info, StreamingContext context)
		: this(ReadSerializedData(info), ReadSerializedTint(info))
	{
	}

	/// <summary>
	/// Gets or sets the tint of the image: when it is not <see cref="Color.Empty"/> (the default), every paint of the
	/// document is drawn with the red, green and blue of the tint and its own alpha (see
	/// <see cref="SvgRenderOptions.TintColor"/>). The next draw, raster or save uses the new value.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The tint applies to every way the image is drawn: DrawImage with or without <see cref="ImageAttributes"/>, the
	/// raster (<c>new Bitmap(svgImage)</c>, <see cref="TextureBrush"/>, saving in a raster format, metafile recording)
	/// and <see cref="Image.GetThumbnailImage"/>. Embedded raster images become a silhouette in the tint. Only the red,
	/// green and blue of the tint are used.
	/// </para>
	/// <para>
	/// The tint is stored in the SVG bytes: saving as <see cref="ImageFormat.Svg"/> (and the
	/// <see cref="ImageConverter"/> and serialization, which save that way) writes the bytes as loaded followed by the
	/// processing instruction <c>&lt;?sdm-tint #AARRGGBB?&gt;</c> after the root element, replacing one that already
	/// ends them; without a tint the bytes are written without that instruction (exactly as loaded when they had
	/// none). Loading such data sets the tint again; a value set after loading wins.
	/// </para>
	/// </remarks>
	[DefaultValue(typeof(Color), "")]
	[UnconditionalSuppressMessage("ReflectionAnalysis", "IL2026:RequiresUnreferencedCode", Justification = "The value is an empty Color: Color's TypeConverterAttribute keeps its converter, and .NET 9 and later suppress this for the same reason.")]
	public Color TintColor
	{
		get => this.tintColor;
		set
		{
			if (this.tintColor == value)
			{
				return;
			}

			this.tintColor = value;
			this.renderOptions = value.IsEmpty ? null : new SvgRenderOptions { TintColor = value };

			// The cached raster has the previous colours.
			this.ResetRaster();
		}
	}

	/// <summary>Gets the render options of the tint, or null without a tint (the defaults).</summary>
	internal SvgRenderOptions? RenderOptions => this.renderOptions;

	/// <summary>
	/// Gets the SVG document of this image.
	/// </summary>
	public SvgDocument Document
	{
		get
		{
			this.ThrowIfDisposed();
			return this.document;
		}
	}

	/// <inheritdoc/>
	private protected override int WidthCore
	{
		get
		{
			this.ThrowIfDisposed();
			return this.width;
		}
	}

	/// <inheritdoc/>
	private protected override int HeightCore
	{
		get
		{
			this.ThrowIfDisposed();
			return this.height;
		}
	}

	/// <summary>Gets the size in 0.01 millimeter units, as for a metafile.</summary>
	private protected override SizeF PhysicalDimensionCore => new(this.Width * 2540F / 96F, this.Height * 2540F / 96F);

	/// <inheritdoc/>
	private protected override float HorizontalResolutionCore => 96F;

	/// <inheritdoc/>
	private protected override float VerticalResolutionCore => 96F;

	/// <inheritdoc/>
	private protected override ImageFormat RawFormatCore
	{
		get
		{
			this.ThrowIfDisposed();
			return ImageFormat.Svg;
		}
	}

	/// <inheritdoc/>
	private protected override PixelFormat PixelFormatCore => PixelFormat.Format32bppArgb;

	/// <summary>Gets the flags of a metafile: scalable, with transparent parts, read-only.</summary>
	private protected override int FlagsCore
		=> (int)(ImageFlags.Scalable | ImageFlags.HasAlpha | ImageFlags.ReadOnly);

	/// <inheritdoc/>
	private protected override int FrameCountCore => 1;

	/// <summary>
	/// Loads an SVG document for an image, with the safe defaults (no resolver, default limits).
	/// </summary>
	/// <param name="data">The SVG or SVGZ bytes.</param>
	/// <returns>The document, which has an <c>svg</c> root.</returns>
	/// <exception cref="ArgumentException">The data is not a valid SVG document ("Parameter is not valid.").</exception>
	internal static SvgDocument LoadDocument(byte[] data)
	{
		Arguments.ThrowIfNull(data);
		SvgDocument document;
		try
		{
			using MemoryStream stream = new(data, writable: false);
			document = SvgDocument.Load(stream, new SvgLoadOptions());
		}
		catch (Exception e) when (e is FormatException or XmlException or InvalidDataException or DecoderFallbackException
			or NotSupportedException or OverflowException or ArgumentException or EndOfStreamException)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, e);
		}

		if (document.Model.Root == null)
		{
			// Not SVG, or a limit was exceeded and nothing was loaded.
			throw new ArgumentException(ImageCodecs.InvalidParameter, new ArgumentException("The data is not an SVG document."));
		}

		return document;
	}

	/// <summary>
	/// Returns the size of the image in whole pixels: the intrinsic size rounded up (a size within 0.001 pixel of a
	/// whole number is that number), at least 1.
	/// </summary>
	/// <param name="size">The intrinsic size of the document.</param>
	/// <returns>The width and height.</returns>
	/// <exception cref="ArgumentException">The size is not finite or exceeds <see cref="MaxSize"/>.</exception>
	internal static (int Width, int Height) GetPixelSize(SizeF size)
	{
		return (ToPixels(size.Width), ToPixels(size.Height));

		static int ToPixels(float value)
		{
			if (!MathCompat.IsFinite(value) || value < 0 || value > MaxSize)
			{
				throw new ArgumentException(ImageCodecs.InvalidParameter, new ArgumentException("The SVG document has an invalid size."));
			}

			return Math.Max(1, (int)Math.Ceiling(value - 0.001));
		}
	}

	/// <summary>
	/// Renders the document into a new transparent 32-bit ARGB raster of the specified size, as
	/// <see cref="SvgDocument.ToBitmap"/> does.
	/// </summary>
	/// <param name="width">The width of the raster, in pixels.</param>
	/// <param name="height">The height of the raster, in pixels.</param>
	/// <returns>The new raster, owned by the caller.</returns>
	/// <exception cref="ArgumentException">The size is not positive or exceeds the raster limits of a metafile.</exception>
	internal PixelBuffer Rasterize(int width, int height)
	{
		SvgDocument source = this.Document;
		if (width <= 0 || height <= 0 || width > PixelBuffer.MaxDimension || height > PixelBuffer.MaxDimension
			|| (long)width * height > Metafile.MaxRasterPixels)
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
			// the transparent background of SvgDocument.ToBitmap, so that both give the same pixels.
			graphics.Clear(Color.Transparent);
			source.Render(graphics, new RectangleF(0, 0, width, height), this.renderOptions);
		}

		return raster;
	}

	/// <summary>
	/// Writes the SVG bytes of the image (<see cref="ImageFormat.Svg"/>): the bytes as loaded, with the tint
	/// instruction of <see cref="TintColor"/> instead of the one they ended with (see <see cref="SvgTintInstruction"/>).
	/// </summary>
	/// <param name="stream">The stream.</param>
	internal void WriteOriginal(Stream stream)
	{
		this.ThrowIfDisposed();
		byte[] bytes = SvgTintInstruction.Write(this.data, this.tintColor);
		stream.Write(bytes, 0, bytes.Length);
	}

	/// <summary>Creates the cached raster of <see cref="Image.Width"/> x <see cref="Image.Height"/> pixels.</summary>
	/// <returns>The raster.</returns>
	private protected override PixelBuffer CreateRaster()
		=> this.Rasterize(this.width, this.height);

	/// <summary>Returns a copy of this image with its own document.</summary>
	/// <returns>The new <see cref="SvgImage"/>.</returns>
	private protected override Image CloneCore()
	{
		this.ThrowIfDisposed();
		return new SvgImage(this.data) { TintColor = this.tintColor };
	}

	/// <summary>As for a metafile, rotating or flipping is not implemented.</summary>
	/// <param name="rotateFlipType">The rotation and flip.</param>
	private protected override void RotateFlipCore(RotateFlipType rotateFlipType)
		=> throw new NotImplementedException("Not implemented.");

	/// <summary>Returns the tint stored in the document (its <c>sdm-tint</c> instruction), or <see cref="Color.Empty"/>.</summary>
	private static Color ReadTint(SvgDocument document)
		=> SvgTintInstruction.TryParse(document.Model.TintInstruction, out Color tint) ? tint : Color.Empty;

	private static byte[] ReadSerializedData(SerializationInfo info)
	{
		Arguments.ThrowIfNull(info);
		SerializationInfoEnumerator enumerator = info.GetEnumerator();
		while (enumerator.MoveNext())
		{
			if (string.Equals(enumerator.Name, "Data", StringComparison.OrdinalIgnoreCase) && enumerator.Value is byte[] array)
			{
				return array;
			}
		}

		throw new SerializationException("Missing image data.");
	}

	private static Color ReadSerializedTint(SerializationInfo info)
	{
		SerializationInfoEnumerator enumerator = info.GetEnumerator();
		while (enumerator.MoveNext())
		{
			if (string.Equals(enumerator.Name, "TintColor", StringComparison.OrdinalIgnoreCase) && enumerator.Value is int argb)
			{
				return Color.FromArgb(argb);
			}
		}

		return Color.Empty;
	}

	private static byte[] ReadFile(string filename)
	{
		Arguments.ThrowIfNull(filename);
		using FileStream stream = new(filename, FileMode.Open, FileAccess.Read);
		return ReadSvgStream(stream);
	}

	/// <summary>Reads the rest of a stream, up to the input limit of the SVG loader.</summary>
	/// <param name="stream">The stream.</param>
	/// <returns>The bytes.</returns>
	private static byte[] ReadSvgStream(Stream stream)
	{
		Arguments.ThrowIfNull(stream);
		try
		{
			return Engine.Codecs.Common.CodecInput.ReadAll(stream, new SvgLimits().MaxInputBytes);
		}
		catch (InvalidDataException e)
		{
			throw new ArgumentException(ImageCodecs.InvalidParameter, e);
		}
	}
}
