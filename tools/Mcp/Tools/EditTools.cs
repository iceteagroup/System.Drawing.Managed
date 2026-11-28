// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SystemDrawing.Mcp.Tools;

/// <summary>
/// Editing the pixels and geometry of documents.
/// </summary>
[McpServerToolType]
public sealed class EditTools : ToolBase
{
	/// <summary>Initializes a new instance of the <see cref="EditTools"/> class.</summary>
	/// <param name="store">The documents.</param>
	/// <param name="options">The options.</param>
	public EditTools(DocumentStoreHandle store, ServerOptions options)
		: base(store, options)
	{
	}

	/// <summary>Resizes a document.</summary>
	[McpServerTool(Name = "resize")]
	[Description("Scales a document to a new size. Raster: resamples every frame (or only the active one). Metafile: scales the vectors. SVG: sets the render size. Give width or height alone to keep the aspect ratio.")]
	public CallToolResult Resize(
		[Description("The document id.")] string doc,
		[Description("The new width in pixels.")] int? width = null,
		[Description("The new height in pixels.")] int? height = null,
		[Description("Raster: 'highBicubic' (default), 'highBilinear', 'bicubic', 'bilinear', 'nearest' (pixel art).")] string? interpolation = null,
		[Description("Raster: resize every frame (default true).")] bool allFrames = true,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		Document d = this.Store.Get(doc);
		if (width is null && height is null)
		{
			throw new ToolException("Pass 'width' and/or 'height'.");
		}

		switch (d)
		{
			case SvgDocumentDoc svg:
				DocumentTools.SetRenderSize(svg, width, height, this.Options);
				break;
			case MetafileDocument metafile:
				{
					(int w, int h) = Target(metafile.Width, metafile.Height, width, height);
					this.Options.CheckSize(w, h);
					metafile.Resize(w, h);
					break;
				}

			case RasterDocument raster:
				{
					InterpolationMode mode = interpolation is null
						? InterpolationMode.HighQualityBicubic
						: Parse.Enum(interpolation, "interpolation", ("nearest", InterpolationMode.NearestNeighbor), ("highBilinear", InterpolationMode.HighQualityBilinear), ("highBicubic", InterpolationMode.HighQualityBicubic));
					foreach (int i in Indices(raster, allFrames))
					{
						Bitmap b = raster.Frames[i].Bitmap;
						(int w, int h) = Target(b.Width, b.Height, width, height);
						this.Options.CheckSize(w, h);
						raster.Replace(i, Raster.Scale(b, w, h, mode));
					}

					raster.ResetState();
					break;
				}
		}

		return Described(d, preview);
	});

	private static (int W, int H) Target(int w, int h, int? width, int? height)
		=> (width ?? Math.Max(1, (int)Math.Round((double)height!.Value * w / h)), height ?? Math.Max(1, (int)Math.Round((double)width!.Value * h / w)));

	private static IEnumerable<int> Indices(RasterDocument raster, bool all) => all ? Enumerable.Range(0, raster.Frames.Count) : new[] { raster.Active };

	/// <summary>Crops a raster document.</summary>
	[McpServerTool(Name = "crop")]
	[Description("Crops a raster document to a rectangle (every frame, or only the active one). The pixel format is kept.")]
	public CallToolResult Crop(
		[Description("The document id.")] string doc,
		[Description("The rectangle to keep [x, y, width, height]; it is clipped to the image.")] int[] rect,
		[Description("Crop every frame (default true).")] bool allFrames = true,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "crop");
		if (rect is not { Length: 4 })
		{
			throw new ToolException("'rect' must be [x, y, width, height].");
		}

		foreach (int i in Indices(raster, allFrames))
		{
			Bitmap b = raster.Frames[i].Bitmap;
			Rectangle r = Rectangle.Intersect(new Rectangle(rect[0], rect[1], rect[2], rect[3]), new Rectangle(0, 0, b.Width, b.Height));
			if (r.Width <= 0 || r.Height <= 0)
			{
				throw new ToolException($"The rectangle does not overlap the {b.Width}x{b.Height} image.");
			}

			Bitmap cropped = b.Clone(r, b.PixelFormat);
			cropped.SetResolution(b.HorizontalResolution, b.VerticalResolution);
			raster.Replace(i, cropped);
		}

		raster.ResetState();
		return Described(raster, preview);
	});

	/// <summary>Rotates and flips a raster document.</summary>
	[McpServerTool(Name = "rotate_flip")]
	[Description("Rotates a raster document by a multiple of 90 degrees and/or flips it (every frame). For other angles, create a bitmap and draw the image with a 'transform' op.")]
	public CallToolResult RotateFlip(
		[Description("The document id.")] string doc,
		[Description("Clockwise rotation: 0, 90, 180 or 270.")] int rotate = 0,
		[Description("Mirror left-right.")] bool flipX = false,
		[Description("Mirror top-bottom.")] bool flipY = false,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "rotate_flip");
		int r = ((rotate % 360) + 360) % 360;
		if (r % 90 != 0)
		{
			throw new ToolException("'rotate' must be 0, 90, 180 or 270.");
		}

		// a vertical flip is a horizontal flip plus 180 degrees.
		if (flipY)
		{
			flipX = !flipX;
			r = (r + 180) % 360;
		}

		RotateFlipType type = (r, flipX) switch
		{
			(0, false) => RotateFlipType.RotateNoneFlipNone,
			(90, false) => RotateFlipType.Rotate90FlipNone,
			(180, false) => RotateFlipType.Rotate180FlipNone,
			(270, false) => RotateFlipType.Rotate270FlipNone,
			(0, true) => RotateFlipType.RotateNoneFlipX,
			(90, true) => RotateFlipType.Rotate90FlipX,
			(180, true) => RotateFlipType.Rotate180FlipX,
			_ => RotateFlipType.Rotate270FlipX,
		};
		foreach (RasterFrame f in raster.Frames)
		{
			f.Bitmap.RotateFlip(type);
		}

		raster.ResetState();
		return Described(raster, preview);
	});

	/// <summary>Changes the canvas of a raster document.</summary>
	[McpServerTool(Name = "resize_canvas")]
	[Description("Changes the canvas size of a raster document without scaling: pads (with 'background') or cuts the image, placed by 'anchor' (every frame).")]
	public CallToolResult ResizeCanvas(
		[Description("The document id.")] string doc,
		[Description("The new width.")] int width,
		[Description("The new height.")] int height,
		[Description("Where the image goes: 'center' (default), 'top-left', 'top', 'top-right', 'left', 'right', 'bottom-left', 'bottom', 'bottom-right'.")] string anchor = "center",
		[Description("The color of the new area (default 'transparent').")] string? background = null,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "resize_canvas");
		this.Options.CheckSize(width, height);
		Color fill = background is null ? Color.Transparent : Parse.Color(background);
		string a = anchor.Trim().ToLowerInvariant().Replace("_", "-").Replace(" ", "-");
		for (int i = 0; i < raster.Frames.Count; i++)
		{
			Bitmap b = raster.Frames[i].Bitmap;
			int x = a.Contains("left") ? 0 : a.Contains("right") ? width - b.Width : (width - b.Width) / 2;
			int y = a.StartsWith("top") ? 0 : a.StartsWith("bottom") ? height - b.Height : (height - b.Height) / 2;
			Bitmap canvas = new(width, height, PixelFormat.Format32bppArgb);
			canvas.SetResolution(b.HorizontalResolution, b.VerticalResolution);
			using (Graphics g = Graphics.FromImage(canvas))
			{
				g.Clear(fill);
				g.CompositingMode = CompositingMode.SourceCopy;
				g.DrawImage(b, new Rectangle(x, y, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel);
			}

			raster.Replace(i, canvas);
		}

		raster.ResetState();
		return Described(raster, preview);
	});

	/// <summary>Converts the pixel format.</summary>
	[McpServerTool(Name = "convert_pixel_format")]
	[Description("Converts the pixel format of a raster document (every frame), e.g. to 8bpp indexed with a palette and dithering, 1bpp black and white, 24bpp RGB or 16bpp grayscale.")]
	public CallToolResult ConvertPixelFormat(
		[Description("The document id.")] string doc,
		[Description("Format32bppArgb, Format32bppPArgb, Format32bppRgb, Format24bppRgb, Format48bppRgb, Format64bppArgb, Format64bppPArgb, Format16bppRgb565, Format16bppRgb555, Format16bppArgb1555, Format16bppGrayScale, Format8bppIndexed, Format4bppIndexed, Format1bppIndexed.")] string pixelFormat,
		[Description("Indexed formats: dithering: 'None', 'Solid', 'Ordered4x4', 'Ordered8x8', 'Ordered16x16', 'Spiral4x4', 'Spiral8x8', 'DualSpiral4x4', 'DualSpiral8x8', 'ErrorDiffusion' (default for indexed).")] string? dither = null,
		[Description("Indexed formats: the palette: 'Optimal' (default, from the image's colors), 'FixedBW', 'FixedHalftone8', 'FixedHalftone27', 'FixedHalftone64', 'FixedHalftone125', 'FixedHalftone216', 'FixedHalftone252', 'FixedHalftone256', 'FixedWebSafe' (alias of 216).")] string? palette = null,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "convert_pixel_format");
		PixelFormat format = Parse.Enum<PixelFormat>(pixelFormat, "pixelFormat");
		bool indexed = (format & PixelFormat.Indexed) != 0;
		foreach (RasterFrame f in raster.Frames)
		{
			if (indexed)
			{
				DitherType ditherType = dither is null ? DitherType.ErrorDiffusion : Parse.Enum<DitherType>(dither, "dither");
				PaletteType paletteType = palette is null ? PaletteType.Optimal : Parse.Enum(palette, "palette", ("FixedWebSafe", PaletteType.FixedHalftone216), ("FixedBW", PaletteType.FixedBlackAndWhite));
				int colors = format == PixelFormat.Format1bppIndexed ? 2 : format == PixelFormat.Format4bppIndexed ? 16 : 256;
				if (format == PixelFormat.Format1bppIndexed && palette is null)
				{
					paletteType = PaletteType.FixedBlackAndWhite;
				}

				ColorPalette? custom = paletteType == PaletteType.Optimal ? ColorPalette.CreateOptimalPalette(colors, false, f.Bitmap) : null;
				f.Bitmap.ConvertFormat(format, ditherType, custom is null ? paletteType : PaletteType.Custom, custom, 50f);
			}
			else
			{
				f.Bitmap.ConvertFormat(format);
			}
		}

		return Described(raster, preview);
	});

	/// <summary>Applies an effect.</summary>
	[McpServerTool(Name = "apply_effect")]
	[Description("""
		Applies an image effect to a raster document (active frame), optionally only inside 'rect'. 'values' by effect:
		blur [radius 0..255, expandEdge 0/1]; sharpen [radius 0..255, amount 0..100];
		brightness_contrast [brightness -255..255, contrast -100..100]; levels [highlight 0..100, midtone -100..100, shadow 0..100];
		color_balance [cyanRed, magentaGreen, yellowBlue each -100..100];
		tint [hue -180..180, amount -100..100] or 'color' + [amount]; grayscale, sepia, invert, vivid (no values);
		curve effects with 'channel' (all, red, green, blue): exposure [-255..255], density [-255..255], contrast_curve [-100..100],
		highlight [-100..100], shadow [-100..100], midtone [-100..100], white_saturation [0..255], black_saturation [0..255];
		color_matrix [25 values, row-major 5x5, rows R G B A W].
		""")]
	public CallToolResult ApplyEffect(
		[Description("The document id.")] string doc,
		[Description("The effect name (see the description).")] string effect,
		[Description("The effect's parameters, in the order listed.")] float[]? values = null,
		[Description("Curve effects: 'all' (default), 'red', 'green', 'blue'.")] string? channel = null,
		[Description("tint: the tint color (instead of a hue).")] string? color = null,
		[Description("Apply only inside [x, y, width, height].")] int[]? rect = null,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "apply_effect");
		float[] v = values ?? Array.Empty<float>();
		float V(int i, float fallback) => i < v.Length ? v[i] : fallback;
		int I(int i, int fallback) => (int)Math.Round(V(i, fallback));
		CurveChannel ch = channel is null ? CurveChannel.All : Parse.Enum<CurveChannel>(channel, "channel");
		using Effect fx = effect.Trim().ToLowerInvariant().Replace("-", "_") switch
		{
			"blur" => new BlurEffect(V(0, 5), V(1, 0) != 0),
			"sharpen" => new SharpenEffect(V(0, 5), V(1, 50)),
			"brightness_contrast" or "brightness" or "contrast" => new BrightnessContrastEffect(I(0, 0), I(1, 0)),
			"levels" => new LevelsEffect(I(0, 100), I(1, 0), I(2, 0)),
			"color_balance" => new ColorBalanceEffect(I(0, 0), I(1, 0), I(2, 0)),
			"tint" => color is not null ? new TintEffect(Parse.Color(color), I(0, 50)) : new TintEffect(I(0, 0), I(1, 50)),
			"grayscale" or "greyscale" => new GrayScaleEffect(),
			"sepia" => new SepiaEffect(),
			"invert" => new InvertEffect(),
			"vivid" => new VividEffect(),
			"exposure" => new ExposureCurveEffect(ch, I(0, 0)),
			"density" => new DensityCurveEffect(ch, I(0, 0)),
			"contrast_curve" => new ContrastCurveEffect(ch, I(0, 0)),
			"highlight" => new HighlightCurveEffect(ch, I(0, 0)),
			"shadow" => new ShadowCurveEffect(ch, I(0, 0)),
			"midtone" => new MidtoneCurveEffect(ch, I(0, 0)),
			"white_saturation" => new WhiteSaturationCurveEffect(ch, I(0, 255)),
			"black_saturation" => new BlackSaturationCurveEffect(ch, I(0, 0)),
			"color_matrix" => new ColorMatrixEffect(Matrix5(v)),
			_ => throw new ToolException($"Unknown effect '{effect}'. See the tool description for the list."),
		};

		// converts indexed formats, which effects cannot change.
		raster.OpenGraphics(out PixelFormat? converted).Dispose();
		Rectangle area = rect is null ? default : rect.Length == 4 ? new Rectangle(rect[0], rect[1], rect[2], rect[3]) : throw new ToolException("'rect' must be [x, y, width, height].");
		raster.Current.ApplyEffect(fx, area);
		return Described(raster, preview, converted is null ? null : new() { ["convertedFrom"] = converted.ToString() });
	});

	private static ColorMatrix Matrix5(float[] v)
	{
		if (v.Length != 25)
		{
			throw new ToolException("color_matrix needs 25 values (5x5, row-major).");
		}

		float[][] rows = Enumerable.Range(0, 5).Select(r => v.Skip(5 * r).Take(5).ToArray()).ToArray();
		return new ColorMatrix(rows);
	}

	/// <summary>Makes a color transparent.</summary>
	[McpServerTool(Name = "make_transparent")]
	[Description("Makes every pixel of a color transparent in a raster document (active frame); without a color, the color of the lower-left pixel (as GDI+).")]
	public CallToolResult MakeTransparent(
		[Description("The document id.")] string doc,
		[Description("The color to remove.")] string? color = null,
		[Description("Attach a preview image (default true).")] bool preview = true) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "make_transparent");
		if (color is null)
		{
			raster.Current.MakeTransparent();
		}
		else
		{
			raster.Current.MakeTransparent(Parse.Color(color));
		}

		return Described(raster, preview);
	});

	/// <summary>Sets the resolution.</summary>
	[McpServerTool(Name = "set_resolution")]
	[Description("Sets the resolution (DPI) of a raster document (every frame), without changing its pixels.")]
	public CallToolResult SetResolution(
		[Description("The document id.")] string doc,
		[Description("Horizontal DPI.")] float dpiX,
		[Description("Vertical DPI (default: dpiX).")] float? dpiY = null) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "set_resolution");
		foreach (RasterFrame f in raster.Frames)
		{
			f.Bitmap.SetResolution(dpiX, dpiY ?? dpiX);
		}

		return Described(raster, preview: false);
	});

	/// <summary>Reads pixels.</summary>
	[McpServerTool(Name = "get_pixels", ReadOnly = true, Idempotent = true)]
	[Description("Reads the pixels of a rectangle (at most 4096 pixels) of any document (metafile and SVG documents are rendered), as rows of #rrggbbaa colors.")]
	public CallToolResult GetPixels(
		[Description("The document id.")] string doc,
		[Description("The rectangle [x, y, width, height] (default: a single pixel [x, y, 1, 1] with x=y=0).")] int[]? rect = null) => this.Run(() =>
	{
		Document d = this.Store.Get(doc);
		Rectangle r = rect is null ? new Rectangle(0, 0, 1, 1) : rect.Length == 4 ? new Rectangle(rect[0], rect[1], rect[2], rect[3]) : throw new ToolException("'rect' must be [x, y, width, height].");
		r = Rectangle.Intersect(r, new Rectangle(0, 0, d.Width, d.Height));
		if (r.Width <= 0 || r.Height <= 0)
		{
			throw new ToolException($"The rectangle is outside the {d.Width}x{d.Height} image.");
		}

		if ((long)r.Width * r.Height > 4096)
		{
			throw new ToolException("At most 4096 pixels per call: use a smaller rectangle (or preview to look at the image).");
		}

		using Bitmap rendered = d is RasterDocument raster ? Raster.ToArgb(raster.Current) : d.Render(d.Width, d.Height);
		string[] rows = new string[r.Height];
		for (int y = 0; y < r.Height; y++)
		{
			rows[y] = string.Join(" ", Enumerable.Range(0, r.Width).Select(x =>
			{
				Color c = rendered.GetPixel(r.X + x, r.Y + y);
				return $"#{c.R:x2}{c.G:x2}{c.B:x2}{c.A:x2}";
			}));
		}

		return Ok(new { doc = d.Id, rect = new[] { r.X, r.Y, r.Width, r.Height }, rows });
	});

	/// <summary>Writes pixels.</summary>
	[McpServerTool(Name = "set_pixels")]
	[Description("Writes individual pixels of a raster document (active frame), replacing them (no blending). At most 65536 per call.")]
	public CallToolResult SetPixels(
		[Description("The document id.")] string doc,
		[Description("The pixels: [{x, y, color}, ...].")] PixelSpec[] pixels,
		[Description("Attach a preview image (default false).")] bool preview = false) => this.Run(() =>
	{
		RasterDocument raster = this.Store.Get<RasterDocument>(doc, "set_pixels");
		if (pixels is null || pixels.Length > 65536)
		{
			throw new ToolException("Pass 1 to 65536 pixels.");
		}

		// converts indexed formats, which SetPixel cannot write.
		raster.OpenGraphics(out _).Dispose();

		Bitmap b = raster.Current;
		int written = 0;
		foreach (PixelSpec p in pixels)
		{
			if (p.X >= 0 && p.Y >= 0 && p.X < b.Width && p.Y < b.Height)
			{
				b.SetPixel(p.X, p.Y, Parse.Color(p.Color));
				written++;
			}
		}

		return Described(raster, preview, new() { ["written"] = written, ["outside"] = pixels.Length - written });
	});
}
