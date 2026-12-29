// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// Creating, loading, saving and inspecting documents.
/// </summary>
[McpServerToolType]
public sealed class DocumentTools : ToolBase
{
	/// <summary>Initializes a new instance of the <see cref="DocumentTools"/> class.</summary>
	/// <param name="store">The documents.</param>
	/// <param name="options">The options.</param>
	public DocumentTools(DocumentStoreHandle store, ServerOptions options)
		: base(store, options)
	{
	}

	/// <summary>Lists the formats.</summary>
	/// <returns>The result.</returns>
	[McpServerTool(Name = "formats", ReadOnly = true, Idempotent = true)]
	[Description("Lists the image formats: what loads, what saves, transparency, frames and the save options of each.")]
	public CallToolResult Formats() => this.Run(() => Ok(new
	{
		formats = Codecs.Describe(),
		documentKinds = new
		{
			raster = "Pixels (one or more frames). Every draw and edit tool works on it.",
			metafile = "Vectors (EMF/EMF+/WMF). draw records operations; saving as emf keeps vectors. Pixel edits need rasterize.",
			svg = "SVG source text, rendered by the SVG engine. Change it with set_svg_source; draw into other documents with an 'image' op.",
		},
	}));

	/// <summary>Creates a bitmap.</summary>
	[McpServerTool(Name = "create_bitmap")]
	[Description("Creates a new raster document (a bitmap). Returns its id, used by every other tool.")]
	public CallToolResult CreateBitmap(
		[Description("Width in pixels.")] int width,
		[Description("Height in pixels.")] int height,
		[Description("Background color (default 'transparent').")] string? background = null,
		[Description("Pixel format: Format32bppArgb (default), Format32bppPArgb, Format32bppRgb, Format24bppRgb, Format48bppRgb, Format64bppArgb, Format16bppRgb565, Format16bppGrayScale, Format8bppIndexed, Format4bppIndexed, Format1bppIndexed. Indexed formats are converted to 32bpp ARGB on the first draw.")] string? pixelFormat = null,
		[Description("Resolution in dots per inch (default 96).")] float dpi = 96,
		[Description("Attach a preview image (default false).")] bool preview = false) => this.Run(() =>
	{
		this.Options.CheckSize(width, height);
		PixelFormat format = pixelFormat is null ? PixelFormat.Format32bppArgb : Parse.Enum<PixelFormat>(pixelFormat, "pixelFormat");
		Bitmap bitmap = new(width, height, format);
		bitmap.SetResolution(dpi, dpi);
		if (background is not null && (format & PixelFormat.Indexed) == 0 && format != PixelFormat.Format16bppGrayScale)
		{
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Parse.Color(background));
		}

		RasterDocument doc = this.Store.Add(new RasterDocument(new List<RasterFrame> { new(bitmap) }, "png"));
		return Described(doc, preview);
	});

	/// <summary>Creates a metafile.</summary>
	[McpServerTool(Name = "create_metafile")]
	[Description("Creates a new vector document (EMF/EMF+). Drawing operations are recorded; save as 'emf' writes them as vectors, any raster format renders them.")]
	public CallToolResult CreateMetafile(
		[Description("Width of the frame in pixels.")] int width,
		[Description("Height of the frame in pixels.")] int height,
		[Description("The records save writes: 'dual' (EMF+ with an EMF fallback, default), 'emfplus', 'emf' (GDI records only; gradients and antialiasing are simplified).")] string? type = null,
		[Description("Background color (default: none, transparent).")] string? background = null) => this.Run(() =>
	{
		this.Options.CheckSize(width, height);
		MetafileDocument doc = new(width, height, type is null ? EmfType.EmfPlusDual : Codecs.ParseEmfType(type));
		if (background is not null)
		{
			Parse.Color(background);
			doc.Ops.Add(new RecordedOp(new DrawOp { Op = "clear", Color = background }, new Dictionary<string, Image>()));
		}

		return Described(this.Store.Add(doc), preview: false);
	});

	/// <summary>Creates an SVG document.</summary>
	[McpServerTool(Name = "create_svg")]
	[Description("Creates an SVG document from SVG text (write the markup yourself: shapes, gradients, filters, text, CSS). Returns its id, the parse warnings and a preview. Save it as svg, or render it to any raster format, emf or an icon.")]
	public CallToolResult CreateSvg(
		[Description("The SVG markup, starting with <svg ...>. Give it a width/height or a viewBox.")] string source,
		[Description("Render width in pixels (default: the SVG's own size).")] int? width = null,
		[Description("Render height in pixels (default: the SVG's own size, or keep the aspect ratio of width).")] int? height = null,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		SvgDocumentDoc doc = new(source);
		try
		{
			SetRenderSize(doc, width, height, this.Options);
		}
		catch
		{
			doc.Dispose();
			throw;
		}

		return Described(this.Store.Add(doc), preview);
	});

	/// <summary>
	/// Sets the render size of an SVG document.
	/// </summary>
	internal static void SetRenderSize(SvgDocumentDoc doc, int? width, int? height, ServerOptions options)
	{
		if (width is null && height is null)
		{
			options.CheckSize(doc.Width, doc.Height);
			return;
		}

		int iw = Math.Max(1, doc.Image.Width);
		int ih = Math.Max(1, doc.Image.Height);
		int w = width ?? (int)Math.Round((double)height!.Value * iw / ih);
		int h = height ?? (int)Math.Round((double)width!.Value * ih / iw);
		options.CheckSize(w, h);
		doc.RenderSize = new Size(w, h);
	}

	/// <summary>Loads a file.</summary>
	[McpServerTool(Name = "load")]
	[Description("Loads an image file (BMP, GIF, JPEG, PNG, TIFF, WebP, ICO, EMF, WMF, SVG, SVGZ; detected from the content, not the extension) from a path or from base64. Animated GIF/WebP, multi-page TIFF and the images of an icon become frames.")]
	public CallToolResult Load(
		[Description("The file path (relative paths resolve against the server's first root folder).")] string? path = null,
		[Description("The file content as base64, instead of a path.")] string? base64 = null,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		byte[] bytes;
		string? full = null;
		if (path is not null)
		{
			full = this.Options.ResolvePath(path, write: false);
			if (!File.Exists(full))
			{
				throw new ToolException($"The file '{full}' does not exist.");
			}

			if (new FileInfo(full).Length > this.Options.MaxFileBytes)
			{
				throw new ToolException($"The file is larger than {this.Options.MaxFileBytes} bytes.");
			}

			bytes = File.ReadAllBytes(full);
		}
		else if (base64 is not null)
		{
			int comma = base64.StartsWith("data:", StringComparison.Ordinal) ? base64.IndexOf(',') : -1;
			bytes = Convert.FromBase64String(comma >= 0 ? base64.Substring(comma + 1) : base64);
		}
		else
		{
			throw new ToolException("Pass 'path' or 'base64'.");
		}

		Document doc = Codecs.Load(bytes, this.Options);
		doc.FilePath = full;
		return Described(this.Store.Add(doc), preview);
	});

	/// <summary>Saves a document.</summary>
	[McpServerTool(Name = "save")]
	[Description("Saves a document to a file, or returns the file as base64 when no path is given. The format comes from 'format', else the path's extension, else the document's own format. Any document saves in any format (see formats).")]
	public CallToolResult Save(
		[Description("The document id.")] string doc,
		[Description("The file path to write (relative to the server's first root folder). Omit to get base64.")] string? path = null,
		[Description("png, jpeg, gif, bmp, tiff, webp, ico, emf, wmf, svg, svgz, or a video of the frames: mp4 (H.264, for browsers and phones; needs an encoder on the server, see formats) or avi (always works).")] string? format = null,
		[Description("jpeg: quality 0-100 (default 75). avi/mp4: quality 1-100 (default 85).")] int? quality = null,
		[Description("tiff: compression lzw (default), none, rle, ccitt3, ccitt4.")] string? compression = null,
		[Description("ico: the sizes to write, e.g. [16, 32, 48, 256] (the active frame is scaled to each).")] int[]? sizes = null,
		[Description("jpeg/bmp: the color transparent pixels are flattened on (default 'white'; avi/mp4: default 'black').")] string? background = null,
		[Description("gif/tiff/avi/mp4: write every frame (default true) or only the active one.")] bool allFrames = true,
		[Description("emf: 'dual' (default), 'emfplus' (much smaller: no plain-EMF copy) or 'emf'.")] string? emfType = null,
		[Description("gif: 'adaptive' (default: one palette of the frames' own colours, shared by all frames) or 'halftone' (the fixed GDI+ palette; gradients band).")] string? palette = null,
		[Description("gif: 'auto' (default: none for animations, which keeps static areas stable; error diffusion for one image), 'none', 'error', 'ordered'.")] string? dither = null,
		[Description("Reload the written file and report what it really holds (frames, delays, loop count, size) with a preview of it (a frame sheet for animations), so no separate check is needed (default true).")] bool verify = true) => this.Run(() =>
	{
		Document d = this.Store.Get(doc);
		string? full = path is null ? null : this.Options.ResolvePath(path, write: true);
		string fmt = Codecs.Normalize(format ?? (full is not null && Path.HasExtension(full) ? Path.GetExtension(full) : DefaultFormat(d)));
		List<string> notes = new();
		byte[] bytes = Codecs.Save(d, fmt, new SaveRequest { Quality = quality, Compression = compression, Sizes = sizes, Background = background, AllFrames = allFrames, EmfType = emfType, Palette = palette, Dither = dither }, notes);
		Dictionary<string, object?> result = new() { ["doc"] = d.Id, ["format"] = fmt, ["bytes"] = bytes.Length, ["notes"] = notes };
		if (full is not null)
		{
			File.WriteAllBytes(full, bytes);
			d.FilePath = full;
			result["path"] = full;
		}
		else
		{
			result["base64"] = Convert.ToBase64String(bytes);
		}

		byte[]? image = null;
		if (verify)
		{
			// A video is not loaded back as a document: its headers and its first picture are read from the file.
			(result["saved"], image) = fmt switch { "avi" => Codecs.DescribeVideo(bytes), "mp4" => (Codecs.DescribeMp4(bytes), null), _ => this.Verify(bytes) };
		}

		return Ok(result, image);
	});

	/// <summary>
	/// Loads written file bytes as a new document would be loaded and describes them, with a preview of the file as saved.
	/// </summary>
	private (Dictionary<string, object?> Info, byte[]? Preview) Verify(byte[] bytes)
	{
		try
		{
			using Document reloaded = Codecs.Load(bytes, this.Options);
			Dictionary<string, object?> info = new()
			{
				["kind"] = reloaded.Kind,
				["width"] = reloaded.Width,
				["height"] = reloaded.Height,
			};
			byte[] preview;
			if (reloaded is RasterDocument raster)
			{
				info["format"] = raster.Format;
				info["pixelFormat"] = raster.Current.PixelFormat.ToString();
				info["frames"] = raster.Frames.Count;
				if (raster.Frames.Count > 1)
				{
					info["delaysMs"] = raster.Frames.Select(f => f.DelayMs).Distinct().ToArray();
					info["loopCount"] = raster.LoopCount;
					info["loops"] = raster.LoopCount == 0 ? "forever" : $"{raster.LoopCount} times";
					info["sizes"] = raster.Frames.Select(f => $"{f.Bitmap.Width}x{f.Bitmap.Height}").Distinct().ToArray();
					preview = Raster.Sheet(raster.Frames.Select(f => f.Bitmap).ToList(), 8, 200);
				}
				else
				{
					preview = Preview(reloaded);
				}
			}
			else
			{
				info["format"] = reloaded.Describe().GetValueOrDefault("format");
				preview = Preview(reloaded);
			}

			return (info, preview);
		}
		catch (Exception e) when (e is ToolException or ArgumentException or ExternalException or InvalidDataException or NotSupportedException)
		{
			return (new() { ["error"] = $"The written file does not load back: {e.Message}" }, null);
		}
	}

	private static string DefaultFormat(Document d) => d switch
	{
		RasterDocument r => r.Format,
		MetafileDocument => "emf",
		SvgDocumentDoc s => s.Compressed ? "svgz" : "svg",
		_ => "png",
	};

	/// <summary>Describes a document.</summary>
	[McpServerTool(Name = "info", ReadOnly = true, Idempotent = true)]
	[Description("Describes a document: kind, format, size, pixel format, resolution, frames, drawing state, SVG warnings.")]
	public CallToolResult Info(
		[Description("The document id.")] string doc,
		[Description("Attach a preview image (default false).")] bool preview = false)
		=> this.Run(() => Described(this.Store.Get(doc), preview));

	/// <summary>Lists the documents.</summary>
	[McpServerTool(Name = "list_documents", ReadOnly = true, Idempotent = true)]
	[Description("Lists the open documents.")]
	public CallToolResult List() => this.Run(() => Ok(new { documents = this.Store.All.Select(d => d.Describe()).ToArray() }));

	/// <summary>Closes a document.</summary>
	[McpServerTool(Name = "close", Destructive = true)]
	[Description("Closes a document and frees its memory (unsaved changes are lost).")]
	public CallToolResult Close([Description("The document id, or '*' for all.")] string doc) => this.Run(() =>
	{
		if (doc == "*")
		{
			foreach (string id in this.Store.All.Select(d => d.Id).ToList())
			{
				this.Store.Close(id);
			}
		}
		else
		{
			this.Store.Close(doc);
		}

		return Ok(new { closed = doc });
	});

	/// <summary>Duplicates a document.</summary>
	[McpServerTool(Name = "duplicate")]
	[Description("Copies a document into a new one (same kind; all frames, metadata, recorded operations or SVG source).")]
	public CallToolResult Duplicate([Description("The document id.")] string doc) => this.Run(() =>
	{
		Document d = this.Store.Get(doc);
		Document copy;
		switch (d)
		{
			case RasterDocument r:
				{
					List<RasterFrame> frames = r.Frames.Select(f =>
					{
						Bitmap b = (Bitmap)f.Bitmap.Clone();
						return new RasterFrame(b, f.DelayMs);
					}).ToList();
					copy = new RasterDocument(frames, r.Format) { Active = r.Active, LoopCount = r.LoopCount };
					break;
				}

			case SvgDocumentDoc s:
				{
					SvgDocumentDoc c = new(s.Source) { RenderSize = s.RenderSize, Compressed = s.Compressed };
					c.Options.TintColor = s.Options.TintColor;
					c.Options.CurrentColor = s.Options.CurrentColor;
					c.Options.Background = s.Options.Background;
					c.Options.Dpi = s.Options.Dpi;
					c.Options.DefaultFontFamily = s.Options.DefaultFontFamily;
					c.Options.DefaultFontSize = s.Options.DefaultFontSize;
					copy = c;
					break;
				}

			case MetafileDocument m:
				{
					byte[] emf = m.RecordEmf(m.Type);
					copy = new MetafileDocument(m.Width, m.Height, m.Type)
					{
						Base = new Metafile(new MemoryStream(emf)),
						BaseBytes = emf,
						BaseFormat = "emf",
					};
					break;
				}

			default:
				throw new ToolException("This document cannot be duplicated.");
		}

		return Described(this.Store.Add(copy), preview: false, new() { ["copyOf"] = d.Id });
	});

	/// <summary>Rasterizes a document.</summary>
	[McpServerTool(Name = "rasterize")]
	[Description("Renders a metafile or SVG document (or a raster one, rescaled) into a raster document, to edit its pixels. Creates a new document unless inPlace is true.")]
	public CallToolResult Rasterize(
		[Description("The document id.")] string doc,
		[Description("Width in pixels (default: the document's; keeps the aspect ratio when only one is given).")] int? width = null,
		[Description("Height in pixels.")] int? height = null,
		[Description("Replace the document itself instead of creating a new one (default false).")] bool inPlace = false,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		Document d = this.Store.Get(doc);
		int w = width ?? (height is int h0 ? (int)Math.Round((double)h0 * d.Width / d.Height) : d.Width);
		int h = height ?? (width is int w0 ? (int)Math.Round((double)w0 * d.Height / d.Width) : d.Height);
		this.Options.CheckSize(w, h);
		Bitmap bitmap = d.Render(w, h);
		RasterDocument raster = new(new List<RasterFrame> { new(bitmap) }, "png");
		if (inPlace)
		{
			this.Store.Replace(d.Id, raster);
			return Described(raster, preview);
		}

		return Described(this.Store.Add(raster), preview, new() { ["renderedFrom"] = d.Id });
	});

	/// <summary>Previews a document.</summary>
	[McpServerTool(Name = "preview", ReadOnly = true, Idempotent = true)]
	[Description("Returns a PNG preview of a document, scaled to fit maxSize. Transparent areas show on a checkerboard unless background says otherwise.")]
	public CallToolResult PreviewTool(
		[Description("The document id.")] string doc,
		[Description("The largest width/height of the preview (16-2048, default 512).")] int maxSize = 512,
		[Description("'checker' (default), 'none' (keep transparency) or a color.")] string background = "checker",
		[Description("The frame of a multi-frame raster document (default: the active frame).")] int? frame = null) => this.Run(() =>
	{
		Document d = this.Store.Get(doc);
		return Ok(new { doc = d.Id, width = d.Width, height = d.Height }, Preview(d, maxSize, background, frame));
	});
}
