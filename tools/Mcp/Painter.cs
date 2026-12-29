// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Barcodes;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SystemDrawing.Mcp;

/// <summary>
/// Runs <see cref="DrawOp"/> operations on a graphics.
/// </summary>
internal sealed class Painter
{
	private readonly Graphics g;
	private readonly float[] baseTransform;
	private readonly Stack<GraphicsState> states = new();

	/// <summary>Initializes a new instance of the <see cref="Painter"/> class.</summary>
	/// <param name="g">The graphics.</param>
	/// <param name="baseTransform">The transform that <c>reset_transform</c> restores.</param>
	public Painter(Graphics g, float[]? baseTransform)
	{
		this.g = g;
		this.baseTransform = baseTransform ?? new float[] { 1, 0, 0, 1, 0, 0 };
	}

	/// <summary>Gets or sets the images of the operations, by <see cref="ImageKey"/>.</summary>
	public IReadOnlyDictionary<string, Image>? Images { get; set; }

	/// <summary>
	/// Gets the key of an image an operation uses.
	/// </summary>
	/// <param name="id">The document.</param>
	/// <param name="frame">The frame.</param>
	/// <param name="raster">Whether a bitmap is required.</param>
	/// <returns>The key.</returns>
	public static string ImageKey(string id, int? frame, bool raster) => $"{id}|{frame}|{(raster ? "r" : "v")}";

	/// <summary>
	/// Lists the images an operation uses.
	/// </summary>
	/// <param name="op">The operation.</param>
	/// <returns>The document, frame and whether a bitmap is required, of each image.</returns>
	public static IEnumerable<(string Id, int? Frame, bool Raster)> Requirements(DrawOp op)
	{
		if (op.Op is "image" or "barcode" && op.Source is not null)
		{
			yield return (op.Source, op.Frame, false);
		}

		if (op.Brush?.Source is { } b && Is(op.Brush.Type, "texture"))
		{
			yield return (b, null, true);
		}

		if (op.Pen?.Brush?.Source is { } p && Is(op.Pen.Brush.Type, "texture"))
		{
			yield return (p, null, true);
		}
	}

	/// <summary>
	/// Runs an operation.
	/// </summary>
	/// <param name="op">The operation.</param>
	/// <param name="index">Its index, for error messages.</param>
	public void Run(DrawOp op, int index)
	{
		try
		{
			this.RunCore(op);
		}
		catch (ToolException e)
		{
			throw new ToolException($"ops[{index}] ('{op.Op}'): {e.Message}");
		}
		catch (Exception e) when (e is ArgumentException or InvalidOperationException or OutOfMemoryException or NotSupportedException or ExternalException)
		{
			throw new ToolException($"ops[{index}] ('{op.Op}'): {e.Message}");
		}
	}

	private static bool Is(string? value, string name) => string.Equals(value, name, StringComparison.OrdinalIgnoreCase);

	private void RunCore(DrawOp op)
	{
		switch (op.Op?.Trim().ToLowerInvariant())
		{
			case "line":
				{
					PointF[] points = Parse.Points(op.Points, 2, "line");
					using Pen pen = this.StrokeOrDefault(op);
					if (points.Length == 2)
					{
						this.g.DrawLine(pen, points[0], points[1]);
					}
					else
					{
						this.g.DrawLines(pen, points);
					}

					break;
				}

			case "rectangle" or "rect":
				{
					RectangleF r = Parse.Rect(op.Rect);
					using GraphicsPath path = new();
					if (op.Radius is float radius && radius > 0)
					{
						path.AddRoundedRectangle(r, new SizeF(Math.Min(2 * radius, Math.Abs(r.Width)), Math.Min(2 * (op.RadiusY ?? radius), Math.Abs(r.Height))));
					}
					else
					{
						path.AddRectangle(r);
					}

					this.FillAndStroke(op, path, "rectangle");
					break;
				}

			case "ellipse" or "circle":
				{
					using GraphicsPath path = new();
					path.AddEllipse(Parse.Rect(op.Rect));
					this.FillAndStroke(op, path, "ellipse");
					break;
				}

			case "arc":
				{
					using Pen pen = this.StrokeOrDefault(op);
					this.g.DrawArc(pen, Parse.Rect(op.Rect), Required(op.StartAngle, "startAngle"), Required(op.SweepAngle, "sweepAngle"));
					break;
				}

			case "pie":
				{
					using GraphicsPath path = new();
					RectangleF pie = Parse.Rect(op.Rect);
					path.AddPie(pie.X, pie.Y, pie.Width, pie.Height, Required(op.StartAngle, "startAngle"), Required(op.SweepAngle, "sweepAngle"));
					this.FillAndStroke(op, path, "pie");
					break;
				}

			case "polygon":
				{
					using GraphicsPath path = new(FillModeOf(op));
					path.AddPolygon(Parse.Points(op.Points, 3, "polygon"));
					this.FillAndStroke(op, path, "polygon");
					break;
				}

			case "bezier" or "beziers":
				{
					PointF[] points = Parse.Points(op.Points, 4, "bezier");
					if ((points.Length - 1) % 3 != 0)
					{
						throw new ToolException("'bezier' needs 4, 7, 10, ... points: a start point and 3 points per segment.");
					}

					using GraphicsPath path = new();
					path.AddBeziers(points);
					if (op.Fill is null && op.Brush is null && op.Stroke is null && op.Pen is null)
					{
						using Pen pen = this.StrokeOrDefault(op);
						this.g.DrawPath(pen, path);
					}
					else
					{
						this.FillAndStroke(op, path, "bezier");
					}

					break;
				}

			case "curve":
				{
					PointF[] points = Parse.Points(op.Points, op.Closed == true ? 3 : 2, "curve");
					float tension = op.Tension ?? 0.5f;
					using GraphicsPath path = new(FillModeOf(op));
					if (op.Closed == true)
					{
						path.AddClosedCurve(points, tension);
						this.FillAndStroke(op, path, "curve");
					}
					else
					{
						path.AddCurve(points, tension);
						using Pen pen = this.StrokeOrDefault(op);
						this.g.DrawPath(pen, path);
					}

					break;
				}

			case "path":
				{
					if (string.IsNullOrWhiteSpace(op.D))
					{
						throw new ToolException("'path' needs 'd' (SVG path data).");
					}

					using GraphicsPath path = SvgPathData.ToPath(op.D, FillModeOf(op));
					if (op.Fill is null && op.Brush is null && op.Stroke is null && op.Pen is null)
					{
						throw new ToolException("Set 'fill'/'brush' and/or 'stroke'/'pen'.");
					}

					this.FillAndStroke(op, path, "path");
					break;
				}

			case "text":
				this.DrawText(op);
				break;
			case "image":
				this.DrawImage(op);
				break;
			case "barcode":
				this.DrawBarcode(op);
				break;
			case "clear":
				this.g.Clear(op.Color is null ? Color.Transparent : Parse.Color(op.Color));
				break;
			case "transform":
				this.Transform(op);
				break;
			case "reset_transform":
				{
					using Matrix m = Parse.Matrix(this.baseTransform);
					this.g.Transform = m;
					break;
				}

			case "clip":
				this.Clip(op);
				break;
			case "reset_clip":
				this.g.ResetClip();
				break;
			case "settings":
				this.Settings(op);
				break;
			case "save":
				this.states.Push(this.g.Save());
				break;
			case "restore":
				if (this.states.Count == 0)
				{
					throw new ToolException("'restore' without a matching 'save' in this draw call.");
				}

				this.g.Restore(this.states.Pop());
				break;
			default:
				throw new ToolException("Unknown op: use line, rectangle, ellipse, arc, pie, polygon, bezier, curve, path, text, image, barcode, clear, transform, reset_transform, clip, reset_clip, settings, save, restore.");
		}
	}

	private static float Required(float? value, string name) => value ?? throw new ToolException($"'{name}' is required.");

	private static FillMode FillModeOf(DrawOp op) => op.FillMode is null ? FillMode.Alternate : Parse.Enum(op.FillMode, "fillMode", ("evenodd", FillMode.Alternate), ("nonzero", FillMode.Winding));

	private void FillAndStroke(DrawOp op, GraphicsPath path, string name)
	{
		using Brush? brush = this.FillBrush(op);
		using Pen? pen = this.StrokePen(op);
		if (brush is null && pen is null)
		{
			throw new ToolException($"'{name}' needs 'fill'/'brush' and/or 'stroke'/'pen'.");
		}

		if (brush is not null)
		{
			this.g.FillPath(brush, path);
		}

		if (pen is not null)
		{
			this.g.DrawPath(pen, path);
		}
	}

	private Brush? FillBrush(DrawOp op)
	{
		if (op.Brush is not null)
		{
			return this.CreateBrush(op.Brush);
		}

		return op.Fill is null ? null : new SolidBrush(Parse.Color(op.Fill));
	}

	private Pen? StrokePen(DrawOp op)
	{
		if (op.Pen is not null)
		{
			return this.CreatePen(op.Pen);
		}

		if (op.Stroke is null)
		{
			return op.StrokeWidth is null ? null : new Pen(Color.Black, op.StrokeWidth.Value);
		}

		return new Pen(Parse.Color(op.Stroke), op.StrokeWidth ?? 1);
	}

	private Pen StrokeOrDefault(DrawOp op) => this.StrokePen(op) ?? new Pen(Color.Black, 1);

	private Pen CreatePen(PenSpec spec)
	{
		float width = spec.Width ?? 1;
		Pen pen;
		if (spec.Brush is not null)
		{
			using Brush brush = this.CreateBrush(spec.Brush);
			pen = new Pen(brush, width);
		}
		else
		{
			pen = new Pen(spec.Color is null ? Color.Black : Parse.Color(spec.Color), width);
		}

		try
		{
			if (spec.DashPattern is { Length: > 0 })
			{
				pen.DashPattern = spec.DashPattern;
			}
			else if (spec.Dash is not null)
			{
				pen.DashStyle = Parse.Enum<DashStyle>(spec.Dash, "dash");
			}

			if (spec.DashOffset is float offset)
			{
				pen.DashOffset = offset;
			}

			if (spec.StartCap is not null)
			{
				SetCap(pen, spec.StartCap, start: true);
			}

			if (spec.EndCap is not null)
			{
				SetCap(pen, spec.EndCap, start: false);
			}

			if (spec.DashCap is not null)
			{
				pen.DashCap = Parse.Enum<DashCap>(spec.DashCap, "dashCap");
			}

			if (spec.Join is not null)
			{
				pen.LineJoin = Parse.Enum<LineJoin>(spec.Join, "join");
			}

			if (spec.MiterLimit is float miter)
			{
				pen.MiterLimit = miter;
			}

			if (spec.Alignment is not null)
			{
				pen.Alignment = Parse.Enum<PenAlignment>(spec.Alignment, "alignment");
			}

			if (spec.Compound is { Length: > 0 })
			{
				pen.CompoundArray = spec.Compound;
			}
		}
		catch
		{
			pen.Dispose();
			throw;
		}

		return pen;
	}

	private static void SetCap(Pen pen, string name, bool start)
	{
		if (Is(name, "arrow"))
		{
			using AdjustableArrowCap cap = new(4, 4, true);
			if (start)
			{
				pen.CustomStartCap = cap;
			}
			else
			{
				pen.CustomEndCap = cap;
			}

			return;
		}

		LineCap value = Parse.Enum<LineCap>(name, start ? "startCap" : "endCap", ("butt", LineCap.Flat));
		if (start)
		{
			pen.StartCap = value;
		}
		else
		{
			pen.EndCap = value;
		}
	}

	private Brush CreateBrush(BrushSpec spec)
	{
		switch (spec.Type?.Trim().ToLowerInvariant() ?? "solid")
		{
			case "solid":
				return new SolidBrush(spec.Color is null ? Color.Black : Parse.Color(spec.Color));
			case "linear":
				{
					(Color[] colors, float[] positions) = Stops(spec);
					LinearGradientBrush brush;
					if (spec.Start is not null || spec.End is not null)
					{
						PointF start = Parse.Point(spec.Start, "start");
						PointF end = Parse.Point(spec.End, "end");
						if (start == end)
						{
							throw new ToolException("'start' and 'end' of a linear gradient must differ.");
						}

						brush = new LinearGradientBrush(start, end, colors[0], colors[^1]);
					}
					else if (spec.Rect is not null)
					{
						RectangleF r = Parse.Rect(spec.Rect);
						if (r.Width <= 0 || r.Height <= 0)
						{
							throw new ToolException("The 'rect' of a linear gradient must have a positive width and height.");
						}

						brush = new LinearGradientBrush(r, colors[0], colors[^1], spec.Angle ?? 0, isAngleScalable: true);
					}
					else
					{
						throw new ToolException("A 'linear' brush needs 'start' and 'end', or 'rect' (and 'angle').");
					}

					brush.InterpolationColors = new ColorBlend { Colors = colors, Positions = positions };
					if (spec.Wrap is not null)
					{
						brush.WrapMode = Parse.Enum<WrapMode>(spec.Wrap, "wrap");
					}

					if (spec.Matrix is not null)
					{
						using Matrix m = Parse.Matrix(spec.Matrix);
						brush.MultiplyTransform(m);
					}

					return brush;
				}

			case "radial":
				{
					(Color[] colors, float[] positions) = Stops(spec);
					RectangleF r = Parse.Rect(spec.Rect, "rect");
					using GraphicsPath ellipse = new();
					ellipse.AddEllipse(r);
					PathGradientBrush brush = new(ellipse);
					brush.CenterPoint = spec.Center is null ? new PointF(r.X + (r.Width / 2), r.Y + (r.Height / 2)) : Parse.Point(spec.Center, "center");

					// path gradient positions run from the edge (0) to the center (1).
					brush.InterpolationColors = new ColorBlend
					{
						Colors = colors.Reverse().ToArray(),
						Positions = positions.Reverse().Select(p => 1 - p).ToArray(),
					};
					if (spec.Matrix is not null)
					{
						using Matrix m = Parse.Matrix(spec.Matrix);
						brush.MultiplyTransform(m);
					}

					return brush;
				}

			case "hatch":
				return new HatchBrush(
					Parse.Enum<HatchStyle>(spec.Hatch ?? throw new ToolException("A 'hatch' brush needs 'hatch' (the HatchStyle)."), "hatch"),
					spec.Color is null ? Color.Black : Parse.Color(spec.Color),
					spec.Background is null ? Color.Transparent : Parse.Color(spec.Background));
			case "texture":
				{
					Image image = this.Image(spec.Source ?? throw new ToolException("A 'texture' brush needs 'source' (a document id)."), null, raster: true);
					TextureBrush brush = new(image, spec.Wrap is null ? WrapMode.Tile : Parse.Enum<WrapMode>(spec.Wrap, "wrap"));
					if (spec.Matrix is not null)
					{
						using Matrix m = Parse.Matrix(spec.Matrix);
						brush.MultiplyTransform(m);
					}

					return brush;
				}

			default:
				throw new ToolException($"Unknown brush type '{spec.Type}': use solid, linear, radial, hatch, texture.");
		}
	}

	private static (Color[] Colors, float[] Positions) Stops(BrushSpec spec)
	{
		if (spec.Colors is not { Length: >= 2 })
		{
			throw new ToolException("A gradient needs 'colors' with 2 or more colors.");
		}

		List<Color> colors = spec.Colors.Select(Parse.Color).ToList();
		List<float> positions;
		if (spec.Positions is null)
		{
			positions = Enumerable.Range(0, colors.Count).Select(i => (float)i / (colors.Count - 1)).ToList();
		}
		else
		{
			if (spec.Positions.Length != colors.Count)
			{
				throw new ToolException("'positions' must have one value per color.");
			}

			positions = spec.Positions.Select(p => Math.Clamp(p, 0, 1)).ToList();
			for (int i = 1; i < positions.Count; i++)
			{
				if (positions[i] < positions[i - 1])
				{
					throw new ToolException("'positions' must increase.");
				}
			}

			// GDI+ blends must start at 0 and end at 1: extend the first and last colors.
			if (positions[0] > 0)
			{
				positions.Insert(0, 0);
				colors.Insert(0, colors[0]);
			}

			if (positions[^1] < 1)
			{
				positions.Add(1);
				colors.Add(colors[^1]);
			}
		}

		return (colors.ToArray(), positions.ToArray());
	}

	private Image Image(string id, int? frame, bool raster)
	{
		if (this.Images is not null && this.Images.TryGetValue(ImageKey(id, frame, raster), out Image? image))
		{
			return image;
		}

		throw new ToolException($"The image of document '{id}' is not available.");
	}

	private void DrawText(DrawOp op)
	{
		if (op.Text is null)
		{
			throw new ToolException("'text' needs 'text'.");
		}

		using Font font = CreateFont(op);
		using StringFormat format = CreateFormat(op);
		bool outline = op.Stroke is not null || op.Pen is not null;
		using Brush? brush = op.Brush is not null || op.Fill is not null ? this.FillBrush(op) : outline ? null : new SolidBrush(Color.Black);

		if (outline)
		{
			using GraphicsPath path = new();
			float emSize = font.Unit == GraphicsUnit.Point ? font.Size * this.g.DpiY / 72f : font.Size;
			if (op.Rect is not null)
			{
				path.AddString(op.Text, font.FontFamily, (int)font.Style, emSize, Parse.Rect(op.Rect), format);
			}
			else
			{
				path.AddString(op.Text, font.FontFamily, (int)font.Style, emSize, Parse.Point(op.Points, "points"), format);
			}

			// outline first, then the fill on top (CSS paint-order: stroke): a halo keeps the letters readable.
			using (Pen pen = this.StrokeOrDefault(op))
			{
				pen.LineJoin = op.Pen?.Join is null ? LineJoin.Round : pen.LineJoin;
				this.g.DrawPath(pen, path);
			}

			if (brush is not null)
			{
				this.g.FillPath(brush, path);
			}

			return;
		}

		if (op.Rect is not null)
		{
			this.g.DrawString(op.Text, font, brush!, Parse.Rect(op.Rect), format);
		}
		else if (op.Points is not null)
		{
			this.g.DrawString(op.Text, font, brush!, Parse.Point(op.Points, "points"), format);
		}
		else
		{
			throw new ToolException("'text' needs 'rect' (a layout box) or 'points' ([x, y], the origin).");
		}
	}

	/// <summary>
	/// Creates the font of a text operation.
	/// </summary>
	/// <param name="op">The operation.</param>
	/// <returns>The font.</returns>
	public static Font CreateFont(DrawOp op)
	{
		FontStyle style = FontStyle.Regular;
		style |= op.Bold == true ? FontStyle.Bold : 0;
		style |= op.Italic == true ? FontStyle.Italic : 0;
		style |= op.Underline == true ? FontStyle.Underline : 0;
		style |= op.Strikeout == true ? FontStyle.Strikeout : 0;
		GraphicsUnit unit = op.FontUnit is null ? GraphicsUnit.Pixel : Parse.Enum(op.FontUnit, "fontUnit", ("px", GraphicsUnit.Pixel), ("pt", GraphicsUnit.Point), ("em", GraphicsUnit.Pixel));
		float size = op.FontSize ?? 16;
		if (size <= 0)
		{
			throw new ToolException("'fontSize' must be positive.");
		}

		FontFamily family = (op.Font ?? "Arial").Trim().ToLowerInvariant() switch
		{
			"sans-serif" or "sans" => FontFamily.GenericSansSerif,
			"serif" => FontFamily.GenericSerif,
			"monospace" or "mono" => FontFamily.GenericMonospace,
			_ => FindFamily(op.Font ?? "Arial"),
		};
		return new Font(family, size, style, unit);
	}

	private static FontFamily FindFamily(string name)
	{
		try
		{
			return new FontFamily(name);
		}
		catch (ArgumentException)
		{
			// GDI+ throws for a family that is not installed; fall back like a missing font in a Font constructor.
			return FontFamily.GenericSansSerif;
		}
	}

	/// <summary>
	/// Creates the string format of a text operation.
	/// </summary>
	/// <param name="op">The operation.</param>
	/// <returns>The format.</returns>
	public static StringFormat CreateFormat(DrawOp op)
	{
		StringFormat format = op.Typographic == true ? (StringFormat)StringFormat.GenericTypographic.Clone() : new StringFormat();
		format.Alignment = Align(op.Align, "align", ("left", StringAlignment.Near), ("right", StringAlignment.Far), ("start", StringAlignment.Near), ("end", StringAlignment.Far));
		format.LineAlignment = Align(op.VAlign, "vAlign", ("top", StringAlignment.Near), ("bottom", StringAlignment.Far), ("middle", StringAlignment.Center));
		if (op.Wrap == false)
		{
			format.FormatFlags |= StringFormatFlags.NoWrap;
		}

		if (op.Rtl == true)
		{
			format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
		}

		if (op.Vertical == true)
		{
			format.FormatFlags |= StringFormatFlags.DirectionVertical;
		}

		if (op.ClipText == false)
		{
			format.FormatFlags |= StringFormatFlags.NoClip;
		}

		if (op.Trimming is not null)
		{
			format.Trimming = Parse.Enum(op.Trimming, "trimming", ("ellipsis", StringTrimming.EllipsisCharacter), ("ellipsisWord", StringTrimming.EllipsisWord), ("ellipsisPath", StringTrimming.EllipsisPath));
		}

		return format;
	}

	private static StringAlignment Align(string? value, string field, params (string, StringAlignment)[] aliases)
		=> value is null ? StringAlignment.Near : Parse.Enum(value, field, aliases);

	private void DrawBarcode(DrawOp op)
	{
		Image? logo = op.Source is null ? null : this.Image(op.Source, op.Frame, raster: false);
		BarcodeOptions options = new()
		{
			ErrorCorrection = op.ErrorCorrection is null
				? logo is null ? BarcodeErrorCorrection.Medium : BarcodeErrorCorrection.High
				: Parse.Enum<BarcodeErrorCorrection>(op.ErrorCorrection, "errorCorrection"),
		};
		BarcodeStyle style = new()
		{
			ForeColor = op.Fill is null ? Color.Black : Parse.Color(op.Fill),
			BackColor = op.Background is null ? Color.White : Parse.Color(op.Background),
			ModuleShape = op.ModuleShape is null ? BarcodeModuleShape.Square : Parse.Enum<BarcodeModuleShape>(op.ModuleShape, "moduleShape"),
			ShowText = op.ShowText ?? true,
			Logo = logo,
			LogoSize = op.LogoSize,
		};
		BarcodeFormat format = op.Format is null ? BarcodeFormat.QrCode : Parse.Enum<BarcodeFormat>(op.Format, "format", ("qr", BarcodeFormat.QrCode));
		Barcode.Create(op.Text ?? throw new ToolException("'barcode' needs 'text'."), format, options).Draw(this.g, Parse.Rect(op.Rect), style);
	}

	private void DrawImage(DrawOp op)
	{
		Image image = this.Image(op.Source ?? throw new ToolException("'image' needs 'source' (a document id)."), op.Frame, raster: false);
		RectangleF src = op.SrcRect is null ? new RectangleF(0, 0, image.Width, image.Height) : Parse.Rect(op.SrcRect, "srcRect");
		PointF[] dest;
		if (op.Points is not null)
		{
			dest = Parse.Points(op.Points, 3, "image");
			if (dest.Length != 3)
			{
				throw new ToolException("'image' takes 3 'points': upper-left, upper-right, lower-left.");
			}
		}
		else
		{
			RectangleF r = op.Rect is null ? new RectangleF(0, 0, src.Width, src.Height) : Parse.Rect(op.Rect);
			dest = new[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom) };
		}

		if (image is SvgImage svg && op.SrcRect is null && op.Opacity is null or >= 1)
		{
			// SVG renders as vectors (a metafile records its shapes, not a bitmap): map the document onto the
			// destination parallelogram and let the SVG renderer draw under that transform.
			GraphicsState state = this.g.Save();
			try
			{
				using Matrix m = new(new RectangleF(0, 0, image.Width, image.Height), dest);
				this.g.MultiplyTransform(m);
				svg.Document.Render(this.g, new RectangleF(0, 0, image.Width, image.Height), new SvgRenderOptions { TintColor = svg.TintColor });
			}
			finally
			{
				this.g.Restore(state);
			}
		}
		else if (op.Opacity is float opacity && opacity < 1)
		{
			using ImageAttributes attributes = new();
			attributes.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Clamp(opacity, 0, 1) });
			this.g.DrawImage(image, dest, src, GraphicsUnit.Pixel, attributes);
		}
		else
		{
			this.g.DrawImage(image, dest, src, GraphicsUnit.Pixel);
		}
	}

	private void Transform(DrawOp op)
	{
		using Matrix local = new();
		PointF origin = op.Origin is null ? PointF.Empty : Parse.Point(op.Origin, "origin");
		bool any = false;
		if (op.Matrix is not null)
		{
			using Matrix m = Parse.Matrix(op.Matrix);
			local.Multiply(m, MatrixOrder.Append);
			any = true;
		}

		if (op.Scale is not null || op.Shear is not null || op.Rotate is not null)
		{
			local.Translate(-origin.X, -origin.Y, MatrixOrder.Append);
			if (op.Scale is not null)
			{
				if (op.Scale.Length is not (1 or 2))
				{
					throw new ToolException("'scale' must be [sx, sy] or [s].");
				}

				local.Scale(op.Scale[0], op.Scale.Length == 2 ? op.Scale[1] : op.Scale[0], MatrixOrder.Append);
			}

			if (op.Shear is not null)
			{
				PointF shear = Parse.Point(op.Shear, "shear");
				local.Shear(shear.X, shear.Y, MatrixOrder.Append);
			}

			if (op.Rotate is float angle)
			{
				local.Rotate(angle, MatrixOrder.Append);
			}

			local.Translate(origin.X, origin.Y, MatrixOrder.Append);
			any = true;
		}

		if (op.Translate is not null)
		{
			PointF t = Parse.Point(op.Translate, "translate");
			local.Translate(t.X, t.Y, MatrixOrder.Append);
			any = true;
		}

		if (!any)
		{
			throw new ToolException("'transform' needs translate, rotate, scale, shear or matrix.");
		}

		this.g.MultiplyTransform(local, op.Append == true ? MatrixOrder.Append : MatrixOrder.Prepend);
	}

	private void Clip(DrawOp op)
	{
		CombineMode mode = op.Combine is null ? CombineMode.Intersect : Parse.Enum<CombineMode>(op.Combine, "combine");
		if (op.D is not null)
		{
			using GraphicsPath path = SvgPathData.ToPath(op.D, FillModeOf(op));
			this.g.SetClip(path, mode);
		}
		else if (op.Points is not null)
		{
			using GraphicsPath path = new(FillModeOf(op));
			path.AddPolygon(Parse.Points(op.Points, 3, "clip"));
			this.g.SetClip(path, mode);
		}
		else if (op.Rect is not null)
		{
			this.g.SetClip(Parse.Rect(op.Rect), mode);
		}
		else
		{
			throw new ToolException("'clip' needs 'rect', 'points' or 'd'.");
		}
	}

	private void Settings(DrawOp op)
	{
		if (op.Antialias is bool aa)
		{
			this.g.SmoothingMode = aa ? SmoothingMode.AntiAlias : SmoothingMode.None;
		}

		if (op.TextRendering is not null)
		{
			this.g.TextRenderingHint = Parse.Enum(op.TextRendering, "textRendering", ("antialias", TextRenderingHint.AntiAlias), ("cleartype", TextRenderingHint.ClearTypeGridFit), ("gridFit", TextRenderingHint.SingleBitPerPixelGridFit), ("singleBit", TextRenderingHint.SingleBitPerPixel), ("system", TextRenderingHint.SystemDefault));
		}

		if (op.Interpolation is not null)
		{
			this.g.InterpolationMode = Parse.Enum(op.Interpolation, "interpolation", ("nearest", InterpolationMode.NearestNeighbor), ("highBilinear", InterpolationMode.HighQualityBilinear), ("highBicubic", InterpolationMode.HighQualityBicubic));
		}

		if (op.Compositing is not null)
		{
			this.g.CompositingMode = Parse.Enum(op.Compositing, "compositing", ("over", CompositingMode.SourceOver), ("copy", CompositingMode.SourceCopy));
		}

		if (op.PixelOffset is not null)
		{
			this.g.PixelOffsetMode = Parse.Enum(op.PixelOffset, "pixelOffset", ("half", PixelOffsetMode.Half), ("none", PixelOffsetMode.None));
		}
	}
}
