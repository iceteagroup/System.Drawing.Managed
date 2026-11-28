// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;

namespace SystemDrawing.Mcp;

/// <summary>
/// An image the agent works on, kept in memory between tool calls.
/// </summary>
internal abstract class Document : IDisposable
{
	/// <summary>Gets or sets the id the agent uses.</summary>
	public string Id { get; set; } = string.Empty;

	/// <summary>Gets the kind: <c>raster</c>, <c>metafile</c> or <c>svg</c>.</summary>
	public abstract string Kind { get; }

	/// <summary>Gets or sets the file the document was loaded from or last saved to.</summary>
	public string? FilePath { get; set; }

	/// <summary>Gets the width in pixels.</summary>
	public abstract int Width { get; }

	/// <summary>Gets the height in pixels.</summary>
	public abstract int Height { get; }

	/// <summary>
	/// Renders the document (its active frame) into a new 32bpp ARGB bitmap of the given size.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns>The bitmap.</returns>
	public abstract Bitmap Render(int width, int height);

	/// <summary>
	/// Creates an independent image of the document to draw into another document: a bitmap, a metafile or an SVG image.
	/// </summary>
	/// <param name="frame">The frame, or null for the active frame.</param>
	/// <param name="raster">Whether a bitmap is required (texture brushes).</param>
	/// <returns>The image, owned by the caller.</returns>
	public abstract Image Snapshot(int? frame, bool raster);

	/// <summary>
	/// Describes the document for the agent.
	/// </summary>
	/// <returns>The description.</returns>
	public virtual Dictionary<string, object?> Describe() => new()
	{
		["id"] = this.Id,
		["kind"] = this.Kind,
		["width"] = this.Width,
		["height"] = this.Height,
		["path"] = this.FilePath,
	};

	/// <inheritdoc/>
	public abstract void Dispose();
}

/// <summary>
/// A frame of a raster document: a page, an animation frame or an icon image.
/// </summary>
internal sealed class RasterFrame
{
	/// <summary>Initializes a new instance of the <see cref="RasterFrame"/> class.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="delayMs">The animation delay in milliseconds.</param>
	public RasterFrame(Bitmap bitmap, int delayMs = 100)
	{
		this.Bitmap = bitmap;
		this.DelayMs = delayMs;
	}

	/// <summary>Gets or sets the bitmap.</summary>
	public Bitmap Bitmap { get; set; }

	/// <summary>Gets or sets the animation delay in milliseconds.</summary>
	public int DelayMs { get; set; }
}

/// <summary>
/// The drawing state that a document keeps between draw calls.
/// </summary>
internal sealed class DrawState : IDisposable
{
	/// <summary>Gets or sets the world transform [m11, m12, m21, m22, dx, dy].</summary>
	public float[] Transform { get; set; } = new float[] { 1, 0, 0, 1, 0, 0 };

	/// <summary>Gets or sets the clip, or null for no clip.</summary>
	public Region? Clip { get; set; }

	/// <summary>Gets or sets the smoothing mode.</summary>
	public SmoothingMode Smoothing { get; set; } = SmoothingMode.AntiAlias;

	/// <summary>Gets or sets the text rendering hint.</summary>
	public TextRenderingHint TextRendering { get; set; } = TextRenderingHint.AntiAlias;

	/// <summary>Gets or sets the interpolation mode.</summary>
	public InterpolationMode Interpolation { get; set; } = InterpolationMode.HighQualityBicubic;

	/// <summary>Gets or sets the compositing mode.</summary>
	public CompositingMode Compositing { get; set; } = CompositingMode.SourceOver;

	/// <summary>Gets or sets the pixel offset mode.</summary>
	public PixelOffsetMode PixelOffset { get; set; } = PixelOffsetMode.Half;

	/// <summary>
	/// Applies the state to a new graphics.
	/// </summary>
	/// <param name="g">The graphics.</param>
	public void Apply(Graphics g)
	{
		g.SmoothingMode = this.Smoothing;
		g.TextRenderingHint = this.TextRendering;
		g.InterpolationMode = this.Interpolation;
		g.CompositingMode = this.Compositing;
		g.PixelOffsetMode = this.PixelOffset;

		// the clip is stored in device coordinates: set it before the transform.
		g.ResetTransform();
		if (this.Clip is not null)
		{
			g.Clip = this.Clip;
		}

		using Matrix m = Parse.Matrix(this.Transform);
		g.Transform = m;
	}

	/// <summary>
	/// Reads the state of a graphics.
	/// </summary>
	/// <param name="g">The graphics.</param>
	public void Capture(Graphics g)
	{
		this.Smoothing = g.SmoothingMode;
		this.TextRendering = g.TextRenderingHint;
		this.Interpolation = g.InterpolationMode;
		this.Compositing = g.CompositingMode;
		this.PixelOffset = g.PixelOffsetMode;
		using (Matrix m = g.Transform)
		{
			this.Transform = m.Elements;
		}

		this.Clip?.Dispose();
		this.Clip = null;
		Region clip = g.Clip;
		if (clip.IsInfinite(g))
		{
			clip.Dispose();
		}
		else
		{
			// the clip of the graphics is in world coordinates: store it in device coordinates, as Apply sets it after the transform.
			using Matrix m = g.Transform;
			clip.Transform(m);
			this.Clip = clip;
		}
	}

	/// <summary>
	/// Describes the state for the agent.
	/// </summary>
	/// <returns>The description.</returns>
	public Dictionary<string, object?> Describe() => new()
	{
		["transform"] = this.Transform,
		["clipped"] = this.Clip is not null,
		["antialias"] = this.Smoothing is SmoothingMode.AntiAlias or SmoothingMode.HighQuality,
		["textRendering"] = this.TextRendering.ToString(),
		["interpolation"] = this.Interpolation.ToString(),
		["compositing"] = this.Compositing.ToString(),
		["pixelOffset"] = this.PixelOffset.ToString(),
	};

	/// <inheritdoc/>
	public void Dispose()
	{
		this.Clip?.Dispose();
		this.Clip = null;
	}
}

/// <summary>
/// A raster document: one bitmap, or the frames of an animation, a multi-page TIFF or an icon.
/// </summary>
internal sealed class RasterDocument : Document
{
	/// <summary>Initializes a new instance of the <see cref="RasterDocument"/> class.</summary>
	/// <param name="frames">The frames.</param>
	/// <param name="format">The format the image was loaded from (the default format of save).</param>
	public RasterDocument(List<RasterFrame> frames, string format)
	{
		this.Frames = frames;
		this.Format = format;
	}

	/// <inheritdoc/>
	public override string Kind => "raster";

	/// <summary>Gets the frames.</summary>
	public List<RasterFrame> Frames { get; }

	/// <summary>Gets or sets the index of the active frame (drawn, edited and previewed).</summary>
	public int Active { get; set; }

	/// <summary>Gets or sets the format the image was loaded from: png, jpeg, gif, bmp, tiff, webp, ico, or png for new images.</summary>
	public string Format { get; set; }

	/// <summary>Gets or sets the number of animation loops (0 = forever).</summary>
	public int LoopCount { get; set; }

	/// <summary>Gets the drawing state kept between draw calls.</summary>
	public DrawState State { get; private set; } = new();

	/// <summary>Gets the bitmap of the active frame.</summary>
	public Bitmap Current => this.Frames[this.Active].Bitmap;

	/// <inheritdoc/>
	public override int Width => this.Current.Width;

	/// <inheritdoc/>
	public override int Height => this.Current.Height;

	/// <summary>
	/// Resets the drawing state, after an edit that changes the geometry of the image.
	/// </summary>
	public void ResetState()
	{
		this.State.Dispose();
		this.State = new DrawState();
	}

	/// <summary>
	/// Replaces the bitmap of a frame and disposes the old one.
	/// </summary>
	/// <param name="index">The frame.</param>
	/// <param name="bitmap">The new bitmap.</param>
	public void Replace(int index, Bitmap bitmap)
	{
		Bitmap old = this.Frames[index].Bitmap;
		if (!ReferenceEquals(old, bitmap))
		{
			CopyProperties(old, bitmap);
			this.Frames[index].Bitmap = bitmap;
			old.Dispose();
		}
	}

	/// <summary>
	/// Opens a graphics on the active frame, with the stored drawing state. Indexed and other formats GDI+ cannot draw
	/// on are converted to 32bpp ARGB first.
	/// </summary>
	/// <param name="converted">Set to the original pixel format when the frame was converted.</param>
	/// <returns>The graphics.</returns>
	public Graphics OpenGraphics(out PixelFormat? converted)
	{
		converted = null;
		Bitmap bitmap = this.Current;
		if ((bitmap.PixelFormat & PixelFormat.Indexed) != 0 || bitmap.PixelFormat is PixelFormat.Format16bppGrayScale or PixelFormat.Format16bppArgb1555 or PixelFormat.Format16bppRgb555 or PixelFormat.Format16bppRgb565)
		{
			converted = bitmap.PixelFormat;
			this.Replace(this.Active, Raster.ToArgb(bitmap));
		}

		Graphics g = Graphics.FromImage(this.Current);
		this.State.Apply(g);
		return g;
	}

	/// <inheritdoc/>
	public override Bitmap Render(int width, int height) => this.RenderFrame(this.Active, width, height);

	/// <summary>
	/// Renders a frame at a size.
	/// </summary>
	/// <param name="index">The frame.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns>A new 32bpp ARGB bitmap.</returns>
	public Bitmap RenderFrame(int index, int width, int height)
	{
		Bitmap source = this.Frames[index].Bitmap;
		if (width == source.Width && height == source.Height)
		{
			return Raster.ToArgb(source);
		}

		return Raster.Scale(source, width, height, InterpolationMode.HighQualityBicubic);
	}

	/// <inheritdoc/>
	public override Image Snapshot(int? frame, bool raster)
	{
		int index = frame ?? this.Active;
		if (index < 0 || index >= this.Frames.Count)
		{
			throw new ToolException($"Document '{this.Id}' has {this.Frames.Count} frame(s): frame {index} does not exist.");
		}

		Bitmap source = this.Frames[index].Bitmap;
		Bitmap copy = Raster.ToArgb(source);
		copy.SetResolution(source.HorizontalResolution, source.VerticalResolution);
		return copy;
	}

	/// <inheritdoc/>
	public override Dictionary<string, object?> Describe()
	{
		Dictionary<string, object?> info = base.Describe();
		Bitmap b = this.Current;
		info["format"] = this.Format;
		info["pixelFormat"] = b.PixelFormat.ToString();
		info["dpi"] = new[] { b.HorizontalResolution, b.VerticalResolution };
		info["frames"] = this.Frames.Count;
		if (this.Frames.Count > 1)
		{
			info["activeFrame"] = this.Active;
		}

		info["drawState"] = this.State.Describe();
		return info;
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		foreach (RasterFrame f in this.Frames)
		{
			f.Bitmap.Dispose();
		}

		this.Frames.Clear();
		this.State.Dispose();
	}

	/// <summary>
	/// Copies the metadata of one bitmap to another.
	/// </summary>
	/// <param name="from">The source.</param>
	/// <param name="to">The destination.</param>
	public static void CopyProperties(Image from, Image to)
	{
		foreach (PropertyItem item in from.PropertyItems)
		{
			try
			{
				to.SetPropertyItem(item);
			}
			catch (Exception e) when (e is ArgumentException or NotSupportedException or ExternalException)
			{
				// a property the destination cannot take.
			}
		}
	}
}

/// <summary>
/// A drawing operation recorded by a metafile document, with the images it draws.
/// </summary>
internal sealed class RecordedOp : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="RecordedOp"/> class.</summary>
	/// <param name="op">The operation.</param>
	/// <param name="images">The snapshots of the images it uses.</param>
	public RecordedOp(DrawOp op, Dictionary<string, Image> images)
	{
		this.Op = op;
		this.Images = images;
	}

	/// <summary>Gets the operation.</summary>
	public DrawOp Op { get; }

	/// <summary>Gets the snapshots of the images it uses, by <see cref="Painter.ImageKey"/>.</summary>
	public Dictionary<string, Image> Images { get; }

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (Image image in this.Images.Values)
		{
			image.Dispose();
		}
	}
}

/// <summary>
/// A vector document (EMF, EMF+ or WMF): an optional loaded metafile, with the drawing operations recorded on top of
/// it. Saving records a new metafile that replays them, so the result stays vectors.
/// </summary>
internal sealed class MetafileDocument : Document
{
	private int width;
	private int height;

	/// <summary>Initializes a new instance of the <see cref="MetafileDocument"/> class.</summary>
	/// <param name="width">The width of the frame in pixels.</param>
	/// <param name="height">The height of the frame in pixels.</param>
	/// <param name="type">The type of metafile that save records.</param>
	public MetafileDocument(int width, int height, EmfType type)
	{
		this.width = width;
		this.height = height;
		this.Type = type;
	}

	/// <inheritdoc/>
	public override string Kind => "metafile";

	/// <summary>Gets or sets the loaded metafile drawn below the recorded operations.</summary>
	public Metafile? Base { get; set; }

	/// <summary>Gets or sets the bytes of the loaded file, saved as they are while nothing was drawn.</summary>
	public byte[]? BaseBytes { get; set; }

	/// <summary>Gets or sets the format of the loaded file: emf or wmf.</summary>
	public string? BaseFormat { get; set; }

	/// <summary>Gets or sets the type of metafile save records.</summary>
	public EmfType Type { get; set; }

	/// <summary>Gets the recorded operations.</summary>
	public List<RecordedOp> Ops { get; } = new();

	/// <summary>Gets or sets the scale of the content (resize).</summary>
	public SizeF ContentScale { get; set; } = new SizeF(1, 1);

	/// <inheritdoc/>
	public override int Width => this.width;

	/// <inheritdoc/>
	public override int Height => this.height;

	/// <summary>Gets a value indicating whether the document is the unchanged loaded file.</summary>
	public bool Unchanged => this.Ops.Count == 0 && this.BaseBytes is not null && this.ContentScale == new SizeF(1, 1);

	/// <summary>
	/// Sets the size of the frame and scales the content to it.
	/// </summary>
	/// <param name="newWidth">The width.</param>
	/// <param name="newHeight">The height.</param>
	public void Resize(int newWidth, int newHeight)
	{
		this.ContentScale = new SizeF(this.ContentScale.Width * newWidth / this.width, this.ContentScale.Height * newHeight / this.height);
		this.width = newWidth;
		this.height = newHeight;
	}

	/// <summary>
	/// Replays the document on a graphics whose transform maps document pixels to its surface.
	/// </summary>
	/// <param name="g">The graphics.</param>
	/// <param name="ops">The operations (default: all recorded).</param>
	public void Replay(Graphics g, IEnumerable<RecordedOp>? ops = null)
	{
		g.ScaleTransform(this.ContentScale.Width, this.ContentScale.Height);
		float[] baseTransform;
		using (Matrix m = g.Transform)
		{
			baseTransform = m.Elements;
		}

		new DrawState { Transform = baseTransform }.Apply(g);
		if (this.Base is not null)
		{
			GraphicsState s = g.Save();
			g.DrawImage(this.Base, new RectangleF(0, 0, this.width / this.ContentScale.Width, this.height / this.ContentScale.Height));
			g.Restore(s);
		}

		Painter painter = new(g, baseTransform);
		int index = 0;
		foreach (RecordedOp op in ops ?? this.Ops)
		{
			painter.Images = op.Images;
			painter.Run(op.Op, index++);
		}
	}

	/// <summary>
	/// Records the document as a new metafile.
	/// </summary>
	/// <param name="type">The type of metafile.</param>
	/// <returns>The EMF bytes.</returns>
	public byte[] RecordEmf(EmfType type)
	{
		if (this.Unchanged && this.BaseFormat == "emf" && this.Ops.Count == 0)
		{
			return this.BaseBytes!;
		}

		using MemoryStream stream = new();
		using (Metafile metafile = new(stream, IntPtr.Zero, new RectangleF(0, 0, this.width, this.height), MetafileFrameUnit.Pixel, type))
		using (Graphics g = Graphics.FromImage(metafile))
		{
			this.Replay(g);
		}

		return stream.ToArray();
	}

	/// <inheritdoc/>
	public override Bitmap Render(int w, int h)
	{
		Bitmap bitmap = new(w, h, PixelFormat.Format32bppArgb);
		try
		{
			using Graphics g = Graphics.FromImage(bitmap);
			g.ScaleTransform((float)w / this.width, (float)h / this.height);
			this.Replay(g);
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}

		return bitmap;
	}

	/// <inheritdoc/>
	public override Image Snapshot(int? frame, bool raster)
		=> raster ? this.Render(this.width, this.height) : new Metafile(new MemoryStream(this.RecordEmf(this.Type)));

	/// <inheritdoc/>
	public override Dictionary<string, object?> Describe()
	{
		Dictionary<string, object?> info = base.Describe();
		info["format"] = this.BaseFormat ?? "emf";
		info["recordType"] = this.Type switch
		{
			EmfType.EmfOnly => "emf",
			EmfType.EmfPlusOnly => "emfplus",
			_ => "dual",
		};
		info["operations"] = this.Ops.Count;
		info["hasLoadedContent"] = this.Base is not null;
		return info;
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		foreach (RecordedOp op in this.Ops)
		{
			op.Dispose();
		}

		this.Ops.Clear();
		this.Base?.Dispose();
		this.Base = null;
	}
}

/// <summary>
/// An SVG document: its source text, parsed and rendered by the SVG engine.
/// </summary>
internal sealed class SvgDocumentDoc : Document
{
	private SvgImage image;

	/// <summary>Initializes a new instance of the <see cref="SvgDocumentDoc"/> class.</summary>
	/// <param name="source">The SVG text.</param>
	public SvgDocumentDoc(string source)
	{
		this.image = Load(source);
		this.Source = source;
	}

	/// <inheritdoc/>
	public override string Kind => "svg";

	/// <summary>Gets the SVG text.</summary>
	public string Source { get; private set; }

	/// <summary>Gets the parsed image.</summary>
	public SvgImage Image => this.image;

	/// <summary>Gets the render options.</summary>
	public SvgRenderOptions Options { get; } = new();

	/// <summary>Gets or sets the size the document renders at, or null for its intrinsic size.</summary>
	public Size? RenderSize { get; set; }

	/// <summary>Gets or sets a value indicating whether the source was compressed (svgz).</summary>
	public bool Compressed { get; set; }

	/// <inheritdoc/>
	public override int Width => this.RenderSize?.Width ?? this.image.Width;

	/// <inheritdoc/>
	public override int Height => this.RenderSize?.Height ?? this.image.Height;

	/// <summary>
	/// Replaces the source: the document is parsed again.
	/// </summary>
	/// <param name="source">The SVG text.</param>
	public void SetSource(string source)
	{
		SvgImage parsed = Load(source);
		this.image.Dispose();
		this.image = parsed;
		this.Source = source;
	}

	/// <inheritdoc/>
	public override Bitmap Render(int width, int height)
	{
		Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
		try
		{
			using Graphics g = Graphics.FromImage(bitmap);
			this.image.Document.Render(g, new RectangleF(0, 0, width, height), this.Options);
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}

		return bitmap;
	}

	/// <inheritdoc/>
	public override Image Snapshot(int? frame, bool raster)
	{
		if (raster)
		{
			return this.Render(this.Width, this.Height);
		}

		SvgImage copy = new(new MemoryStream(Encoding.UTF8.GetBytes(this.Source)), this.Options.TintColor);
		return copy;
	}

	/// <inheritdoc/>
	public override Dictionary<string, object?> Describe()
	{
		Dictionary<string, object?> info = base.Describe();
		info["format"] = this.Compressed ? "svgz" : "svg";
		info["intrinsicSize"] = new[] { this.image.Width, this.image.Height };
		info["sourceLength"] = this.Source.Length;
		info["warnings"] = this.image.Document.Warnings.Select(w => w.ElementId is null ? $"{w.Kind}: {w.Message}" : $"{w.Kind} (#{w.ElementId}): {w.Message}").ToArray();
		if (!this.Options.TintColor.IsEmpty)
		{
			info["tint"] = Parse.Hex(this.Options.TintColor);
		}

		return info;
	}

	/// <inheritdoc/>
	public override void Dispose() => this.image.Dispose();

	private static SvgImage Load(string source)
	{
		try
		{
			return new SvgImage(new MemoryStream(Encoding.UTF8.GetBytes(source)));
		}
		catch (Exception e) when (e is ArgumentException or SvgFormatException or System.Xml.XmlException or InvalidDataException)
		{
			throw new ToolException($"The SVG is not valid: {e.Message}");
		}
	}
}

/// <summary>
/// The open documents.
/// </summary>
internal sealed class DocumentStore : IDisposable
{
	private readonly Dictionary<string, Document> documents = new(StringComparer.Ordinal);
	private readonly ServerOptions options;
	private int next;

	/// <summary>Initializes a new instance of the <see cref="DocumentStore"/> class.</summary>
	/// <param name="options">The server options.</param>
	public DocumentStore(ServerOptions options) => this.options = options;

	/// <summary>Gets the lock every tool call holds: documents are not thread-safe.</summary>
	public object Sync { get; } = new();

	/// <summary>Gets the open documents.</summary>
	public IEnumerable<Document> All => this.documents.Values;

	/// <summary>
	/// Adds a document and gives it an id.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <returns>The document.</returns>
	public T Add<T>(T document)
		where T : Document
	{
		if (this.documents.Count >= this.options.MaxDocuments)
		{
			document.Dispose();
			throw new ToolException($"{this.documents.Count} documents are open, the limit (--max-documents): close some first.");
		}

		document.Id = "d" + (++this.next).ToString(System.Globalization.CultureInfo.InvariantCulture);
		this.documents.Add(document.Id, document);
		return document;
	}

	/// <summary>
	/// Gets a document.
	/// </summary>
	/// <param name="id">The id.</param>
	/// <returns>The document.</returns>
	public Document Get(string id)
	{
		if (this.documents.TryGetValue(id ?? string.Empty, out Document? document))
		{
			return document;
		}

		string open = this.documents.Count == 0 ? "none" : string.Join(", ", this.documents.Keys);
		throw new ToolException($"No document '{id}' is open (open: {open}). Load or create one first.");
	}

	/// <summary>
	/// Gets a document of a kind.
	/// </summary>
	/// <typeparam name="T">The kind.</typeparam>
	/// <param name="id">The id.</param>
	/// <param name="what">What the tool does, for the error message.</param>
	/// <returns>The document.</returns>
	public T Get<T>(string id, string what)
		where T : Document
	{
		Document document = this.Get(id);
		if (document is T typed)
		{
			return typed;
		}

		string kind = typeof(T) == typeof(RasterDocument) ? "raster" : typeof(T) == typeof(SvgDocumentDoc) ? "svg" : "metafile";
		string hint = kind == "raster" ? " Use rasterize to make a raster copy of it." : string.Empty;
		throw new ToolException($"{what} needs a {kind} document; '{id}' is a {document.Kind} document.{hint}");
	}

	/// <summary>
	/// Replaces a document under the same id.
	/// </summary>
	/// <param name="id">The id.</param>
	/// <param name="document">The new document.</param>
	public void Replace(string id, Document document)
	{
		Document old = this.Get(id);
		document.Id = id;
		document.FilePath ??= old.FilePath;
		this.documents[id] = document;
		old.Dispose();
	}

	/// <summary>
	/// Closes a document.
	/// </summary>
	/// <param name="id">The id.</param>
	public void Close(string id)
	{
		Document document = this.Get(id);
		this.documents.Remove(id);
		document.Dispose();
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (Document d in this.documents.Values)
		{
			d.Dispose();
		}

		this.documents.Clear();
	}
}
