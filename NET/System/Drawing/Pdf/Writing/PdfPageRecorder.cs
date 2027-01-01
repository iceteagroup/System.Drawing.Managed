// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Text;
using System.Globalization;
using System.Numerics;
using System.Text;
using ScanRegion = System.Drawing.Engine.Raster.ScanRegion;
using EngineCombineMode = System.Drawing.Engine.Raster.CombineMode;

namespace System.Drawing.Pdf.Writing;

/// <summary>
/// The recorder of a <see cref="Graphics"/> that draws a PDF page: every drawing call becomes PDF content (paths,
/// fills, strokes, clips, images), so the page stays vector at any zoom.
/// </summary>
/// <remarks>
/// <para>
/// Device space is the page in pixels at <see cref="DeviceDpi"/>, top-left origin; the content stream starts with the
/// mapping to PDF user space (points, bottom-left origin). Each drawing call reads the state of the graphics (world and
/// page transformation, clip) instead of following the state calls, so the content is a sequence of self-contained
/// <c>q ... Q</c> groups under the current clip.
/// </para>
/// <para>
/// Mapped to PDF (specification 8.4, 8.5): paths and fill modes; solid colours and alpha (ExtGState); pens whose caps,
/// joins, miter limit and dashes PDF has (other pens are widened to outlines); clips as clipping paths (combinations
/// other than intersections and exclusions as their scans); bitmaps as image XObjects. Brushes other than solid ones (gradients,
/// hatches, textures) are drawn as a raster of the shape at twice the device resolution, clipped by the shape's
/// vector outline. Text is written as glyph outlines (vector, not selectable yet). Metafiles and SVG images drawn on
/// the page are played as vectors through the graphics.
/// </para>
/// </remarks>
internal sealed class PdfPageRecorder : GraphicsRecorder
{
	/// <summary>The resolution of device space: pixels per inch.</summary>
	public const float DeviceDpi = 96F;

	/// <summary>The scale of the raster islands (non-solid brushes) relative to device space.</summary>
	private const float IslandScale = 2F;

	/// <summary>The largest raster island, in pixels.</summary>
	private const long MaxIslandPixels = 16L * 1024 * 1024;

	/// <summary>The steps per device pixel of a region that is written as the rectangles of its scans.</summary>
	private const float RegionScale = 4F;

	/// <summary>How far in texels a source rectangle may exceed an image by rounding, before the wrap mode counts.</summary>
	private const float WrapTolerance = 0.01F;

	/// <summary>The clip that lets nothing through.</summary>
	private const string NoArea = "0 0 0 0 re W n\n";

	private readonly PdfObjectWriter writer;
	private readonly double widthPoints;
	private readonly double heightPoints;
	private readonly StringBuilder content = new();
	private readonly Dictionary<string, string> extGStates = new();
	private readonly Dictionary<string, int> xObjects = new();
	private readonly Dictionary<string, int> fonts = new();
	private readonly Dictionary<string, int> shadings = new();
	private readonly Dictionary<string, int> patterns = new();
	private readonly Dictionary<string, string> patternKeys = new();
	private readonly Dictionary<(Image Image, Rectangle Texels), int> textureImages = new();
	private string currentClip = string.Empty;
	private RegionNode? lastClipNode;
	private string lastClip = string.Empty;
	private bool completed;

	/// <summary>Initializes a new instance of the <see cref="PdfPageRecorder"/> class.</summary>
	/// <param name="writer">The writer of the file.</param>
	/// <param name="widthPoints">The width of the page in points.</param>
	/// <param name="heightPoints">The height of the page in points.</param>
	public PdfPageRecorder(PdfObjectWriter writer, double widthPoints, double heightPoints)
	{
		this.writer = writer;
		this.widthPoints = widthPoints;
		this.heightPoints = heightPoints;

		// Device pixels (y down) to points (y up).
		double k = 72.0 / DeviceDpi;
		this.content.Append(N(k)).Append(" 0 0 ").Append(N(-k)).Append(" 0 ").Append(N(heightPoints)).Append(" cm\n");
	}

	/// <summary>Gets the size of the page in device pixels.</summary>
	public SizeF DeviceSize => new((float)(this.widthPoints * DeviceDpi / 72.0), (float)(this.heightPoints * DeviceDpi / 72.0));

	/// <inheritdoc/>
	public override bool PlaysVectorImages => true;

	/// <summary>Writes the content stream and the page (once; the graphics calls this when it is disposed).</summary>
	public void Complete()
	{
		if (this.completed)
		{
			return;
		}

		this.completed = true;
		this.SetClip(string.Empty);
		int contentId = this.writer.Allocate();
		this.writer.WriteStream(contentId, string.Empty, Encoding.ASCII.GetBytes(this.content.ToString()));

		StringBuilder resources = new("<<");
		if (this.extGStates.Count > 0)
		{
			resources.Append(" /ExtGState <<");
			foreach (KeyValuePair<string, string> gs in this.extGStates)
			{
				resources.Append(" /").Append(gs.Key).Append(' ').Append(gs.Value);
			}

			resources.Append(" >>");
		}

		if (this.shadings.Count > 0)
		{
			resources.Append(" /Shading <<");
			foreach (KeyValuePair<string, int> sh in this.shadings)
			{
				resources.Append(" /").Append(sh.Key).Append(' ').Append(PdfObjectWriter.Reference(sh.Value));
			}

			resources.Append(" >>");
		}

		if (this.patterns.Count > 0)
		{
			resources.Append(" /Pattern <<");
			foreach (KeyValuePair<string, int> pt in this.patterns)
			{
				resources.Append(" /").Append(pt.Key).Append(' ').Append(PdfObjectWriter.Reference(pt.Value));
			}

			resources.Append(" >>");
		}

		if (this.fonts.Count > 0)
		{
			resources.Append(" /Font <<");
			foreach (KeyValuePair<string, int> f in this.fonts)
			{
				resources.Append(" /").Append(f.Key).Append(' ').Append(PdfObjectWriter.Reference(f.Value));
			}

			resources.Append(" >>");
		}

		if (this.xObjects.Count > 0)
		{
			resources.Append(" /XObject <<");
			foreach (KeyValuePair<string, int> x in this.xObjects)
			{
				resources.Append(" /").Append(x.Key).Append(' ').Append(PdfObjectWriter.Reference(x.Value));
			}

			resources.Append(" >>");
		}

		resources.Append(" >>");
		this.writer.AddPage(this.widthPoints, this.heightPoints, resources.ToString(), contentId);
	}

	// ---------------------------------------------------------------- drawing

	/// <inheritdoc/>
	public override void Clear(Graphics g, Color color)
	{
		SizeF size = this.DeviceSize;
		this.BeginDraw(g);
		this.content.Append("q\n");
		this.AppendFillColor(color);
		this.content.Append("0 0 ").Append(N(size.Width)).Append(' ').Append(N(size.Height)).Append(" re f\nQ\n");
	}

	/// <inheritdoc/>
	public override void FillRects(Graphics g, Brush brush, ReadOnlySpan<RectangleF> rects)
	{
		PathGeometry path = new(FillRule.NonZero);
		foreach (RectangleF r in rects)
		{
			if (r.Width > 0 && r.Height > 0)
			{
				path.AddRectangle(r);
			}
		}

		this.Fill(g, brush, path);
	}

	/// <inheritdoc/>
	public override void DrawRects(Graphics g, Pen pen, ReadOnlySpan<RectangleF> rects)
	{
		PathGeometry path = new(FillRule.NonZero);
		foreach (RectangleF r in rects)
		{
			path.AddRectangle(r);
		}

		this.Stroke(g, pen, path);
	}

	/// <inheritdoc/>
	public override void FillPolygon(Graphics g, Brush brush, ReadOnlySpan<PointF> points, bool winding)
	{
		using GraphicsPath path = new(winding ? FillMode.Winding : FillMode.Alternate);
		path.AddPolygon(points.ToArray());
		this.Fill(g, brush, path.ToGeometry());
	}

	/// <inheritdoc/>
	public override void DrawLines(Graphics g, Pen pen, ReadOnlySpan<PointF> points, bool closed)
	{
		using GraphicsPath path = new();
		path.AddLines(points.ToArray());
		if (closed)
		{
			path.CloseFigure();
		}

		this.Stroke(g, pen, path.ToGeometry());
	}

	/// <inheritdoc/>
	public override void Ellipse(Graphics g, EmfPlusRecordKind kind, Brush? brush, Pen? pen, RectangleF rect, float startAngle, float sweepAngle)
	{
		using GraphicsPath path = new();
		switch (kind)
		{
			case EmfPlusRecordKind.DrawArc:
				path.AddArc(rect, startAngle, sweepAngle);
				break;
			case EmfPlusRecordKind.DrawPie:
			case EmfPlusRecordKind.FillPie:
				path.AddPie(rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);
				break;
			default:
				path.AddEllipse(rect);
				break;
		}

		if (brush != null)
		{
			this.Fill(g, brush, path.ToGeometry());
		}

		if (pen != null)
		{
			this.Stroke(g, pen, path.ToGeometry());
		}
	}

	/// <inheritdoc/>
	public override void DrawBeziers(Graphics g, Pen pen, ReadOnlySpan<PointF> points)
	{
		using GraphicsPath path = new();
		path.AddBeziers(points.ToArray());
		this.Stroke(g, pen, path.ToGeometry());
	}

	/// <inheritdoc/>
	public override void DrawCurve(Graphics g, Pen pen, ReadOnlySpan<PointF> points, int offset, int segments, float tension, GraphicsPath path)
		=> this.Stroke(g, pen, path.ToGeometry());

	/// <inheritdoc/>
	public override void ClosedCurve(Graphics g, Brush? brush, Pen? pen, ReadOnlySpan<PointF> points, float tension, bool winding, GraphicsPath path)
	{
		PathGeometry geometry = path.ToGeometry();
		geometry.FillRule = winding ? FillRule.NonZero : FillRule.EvenOdd;
		if (brush != null)
		{
			this.Fill(g, brush, geometry);
		}

		if (pen != null)
		{
			this.Stroke(g, pen, geometry);
		}
	}

	/// <inheritdoc/>
	public override void FillPath(Graphics g, Brush brush, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding)
	{
		PathGeometry geometry = new(winding ? FillRule.NonZero : FillRule.EvenOdd);
		geometry.SetData(points, types);
		this.Fill(g, brush, geometry);
	}

	/// <inheritdoc/>
	public override void DrawPath(Graphics g, Pen pen, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding)
	{
		PathGeometry geometry = new(winding ? FillRule.NonZero : FillRule.EvenOdd);
		geometry.SetData(points, types);
		this.Stroke(g, pen, geometry);
	}

	/// <inheritdoc/>
	public override void FillRegion(Graphics g, Brush brush, Region region)
	{
		Matrix3x2 worldToDevice = g.GetWorldToDevice();
		if (!Matrix3x2.Invert(worldToDevice, out Matrix3x2 inverse))
		{
			return;
		}

		// The scans of a region are whole units, so they are taken on the page: a unit of the world can be an inch.
		ScanRegion scans = FineScans(region, worldToDevice);
		if (scans.IsEmpty)
		{
			return;
		}

		RectangleF bounds;
		if (region.Node is RectRegionNode or PathRegionNode)
		{
			bounds = region.GetBounds();
		}
		else
		{
			// Only the part on the page: excluding from the infinite region leaves one that is as large.
			RectangleF device = scans.GetBounds();
			device = new RectangleF(device.X / RegionScale, device.Y / RegionScale, device.Width / RegionScale, device.Height / RegionScale);
			device.Intersect(new RectangleF(PointF.Empty, this.DeviceSize));
			bounds = TransformBounds(device, inverse);
		}

		string? clip = this.ClipOperators(region, worldToDevice);
		PathGeometry rect = new(FillRule.NonZero);
		rect.AddRectangle(bounds);
		this.Fill(g, brush, rect, clip);
	}

	/// <inheritdoc/>
	public override void DrawString(Graphics g, string text, Font font, Brush brush, RectangleF layout, StringFormat? format)
	{
		if (brush is SolidBrush solid && this.TryDrawText(g, text, font, solid.Color, layout, format))
		{
			return;
		}

		using GraphicsPath path = new();
		float emSize = g.GetEmSize(font);
		path.AddText(text, TextLayoutBridge.CreateLayoutFont(font, emSize), layout, GetLayoutFormat(g, font, emSize, format));
		if (path.PointCount == 0)
		{
			return;
		}

		// GDI+ clips the text to the layout rectangle unless NoClip is set (only the axes with a size).
		string? clip = null;
		bool noClip = format != null && (format.FormatFlags & StringFormatFlags.NoClip) != 0;
		if (!noClip && (layout.Width > 0 || layout.Height > 0))
		{
			RectangleF bounds = path.GetBounds();
			float left = layout.Width > 0 ? layout.Left : Math.Min(bounds.Left, layout.Left) - 1;
			float right = layout.Width > 0 ? layout.Right : Math.Max(bounds.Right, layout.Left) + 1;
			float top = layout.Height > 0 ? layout.Top : Math.Min(bounds.Top, layout.Top) - 1;
			float bottom = layout.Height > 0 ? layout.Bottom : Math.Max(bounds.Bottom, layout.Top) + 1;
			clip = N(left) + " " + N(top) + " " + N(right - left) + " " + N(bottom - top) + " re W n\n";
		}

		PathGeometry geometry = path.ToGeometry();
		geometry.FillRule = FillRule.NonZero;
		this.Fill(g, brush, geometry, clip);
	}

	// The CSS layout is that of the graphics when it was set there: its text is where a browser and the screen have it.
	private static TextLayoutFormat GetLayoutFormat(Graphics g, Font font, float emSize, StringFormat? format)
		=> g.TextLayoutModeOverride == TextLayoutMode.Css
			? TextLayoutBridge.ToLayoutFormat(format, TextLayoutMode.Css, TextLayoutBridge.GetUnitsPerCssPixel(font, emSize), g.CssTextOptionsSnapshot)
			: TextLayoutBridge.ToLayoutFormat(format, TextLayoutBridge.DefaultTextLayoutMode, 1F);

	/// <summary>
	/// Draws a string as PDF text (9.4): the glyphs of the layout shown with their embedded TrueType faces, so viewers can
	/// select, search and copy it. Returns <see langword="false"/> when a glyph cannot be shown that way (CFF or variable
	/// faces, colour glyphs, simulated bold or italic): the caller then draws the outlines.
	/// </summary>
	private bool TryDrawText(Graphics g, string text, Font font, Color color, RectangleF layoutRect, StringFormat? format)
	{
		float emSize = g.GetEmSize(font);
		if (text.Length == 0 || !(emSize > 0) || float.IsInfinity(emSize))
		{
			return false;
		}

		TextLayout layout = TextLayout.Rent();
		try
		{
			layout.Run(text, TextLayoutBridge.CreateLayoutFont(font, emSize), layoutRect, GetLayoutFormat(g, font, emSize, format));
			ReadOnlySpan<PlacedGlyph> glyphs = layout.Glyphs;
			foreach (PlacedGlyph glyph in glyphs)
			{
				LayoutFace face = layout.Faces[glyph.FaceIndex];
				if (face.IsColorGlyph(glyph.Glyph) || !PdfFonts.CanEmbed(face.Face))
				{
					return false;
				}
			}

			if (color.A == 0 || (glyphs.Length == 0 && layout.Decorations.Count == 0))
			{
				return true;
			}

			Matrix3x2 toWorld = layout.LayoutToWorld;
			this.BeginDraw(g);
			this.content.Append("q\n");
			this.AppendMatrix(g.GetWorldToDevice());

			// GDI+ clips the text to the layout rectangle unless NoClip is set (only the axes with a size).
			bool noClip = format != null && (format.FormatFlags & StringFormatFlags.NoClip) != 0;
			if (!noClip && (layoutRect.Width > 0 || layoutRect.Height > 0))
			{
				RectangleF ink = TransformBounds(layout.InkBounds, toWorld);
				float left = layoutRect.Width > 0 ? layoutRect.Left : Math.Min(ink.Left, layoutRect.Left) - 1;
				float right = layoutRect.Width > 0 ? layoutRect.Right : Math.Max(ink.Right, layoutRect.Left) + 1;
				float top = layoutRect.Height > 0 ? layoutRect.Top : Math.Min(ink.Top, layoutRect.Top) - 1;
				float bottom = layoutRect.Height > 0 ? layoutRect.Bottom : Math.Max(ink.Bottom, layoutRect.Top) + 1;
				this.content.Append(N(left)).Append(' ').Append(N(top)).Append(' ').Append(N(right - left)).Append(' ').Append(N(bottom - top)).Append(" re W n\n");
			}

			this.AppendFillColor(color);
			this.AppendStrokeColor(color);
			if (glyphs.Length > 0)
			{
				this.AppendGlyphRuns(layout, emSize, toWorld);
			}

			foreach (RectangleF d in layout.Decorations)
			{
				Vector2 a = Vector2.Transform(new Vector2(d.Left, d.Top), toWorld), b = Vector2.Transform(new Vector2(d.Right, d.Top), toWorld);
				Vector2 c = Vector2.Transform(new Vector2(d.Right, d.Bottom), toWorld), e = Vector2.Transform(new Vector2(d.Left, d.Bottom), toWorld);
				this.content.Append(N(a.X)).Append(' ').Append(N(a.Y)).Append(" m\n").Append(N(b.X)).Append(' ').Append(N(b.Y)).Append(" l\n")
					.Append(N(c.X)).Append(' ').Append(N(c.Y)).Append(" l\n").Append(N(e.X)).Append(' ').Append(N(e.Y)).Append(" l\nh\nf\n");
			}

			this.content.Append("Q\n");
			return true;
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}

	/// <summary>
	/// Writes the glyphs of a layout as text objects: one <c>TJ</c> per run of glyphs of one face on one baseline, the
	/// layout's positions kept with adjustments to the advances of the embedded widths.
	/// </summary>
	private void AppendGlyphRuns(TextLayout layout, float emSize, in Matrix3x2 toWorld)
	{
		ReadOnlySpan<PlacedGlyph> glyphs = layout.Glyphs;
		ReadOnlySpan<(int Start, int Count)> sources = layout.GlyphSources;
		ReadOnlySpan<char> chars = layout.Text;
		string size = N(emSize);
		this.content.Append("BT\n");
		int i = 0;
		while (i < glyphs.Length)
		{
			PlacedGlyph first = glyphs[i];
			PdfFonts.Font pdfFont = this.writer.Fonts.Get(this.writer, layout.Faces[first.FaceIndex].Face);
			string name = "F" + pdfFont.Id.ToString(CultureInfo.InvariantCulture);
			this.fonts[name] = pdfFont.Id;

			// Text space: glyph space y up, at the glyph's pen position on its baseline; simulated italic shears it as the
			// outlines are sheared, simulated bold strokes the glyphs as wide as the outlines are emboldened.
			LayoutFace layoutFace = layout.Faces[first.FaceIndex];
			Matrix3x2 tm = new Matrix3x2(1, 0, 0, -1, first.X, first.Y) * toWorld;
			if (layoutFace.SimulateItalic)
			{
				tm = new Matrix3x2(1, 0, SyntheticStyle.ItalicShear, 1, 0, 0) * tm;
			}

			this.content.Append(layoutFace.SimulateBold ? N(2 * SyntheticStyle.GetBoldOffset(emSize)) + " w 1 j 2 Tr\n" : "0 Tr\n");
			this.content.Append('/').Append(name).Append(' ').Append(size).Append(" Tf\n")
				.Append(N(tm.M11)).Append(' ').Append(N(tm.M12)).Append(' ').Append(N(tm.M21)).Append(' ')
				.Append(N(tm.M22)).Append(' ').Append(N(tm.M31)).Append(' ').Append(N(tm.M32)).Append(" Tm\n[<");
			float pen = first.X;
			int k = i;
			for (; k < glyphs.Length; k++)
			{
				PlacedGlyph glyph = glyphs[k];
				if (k > i && (glyph.FaceIndex != first.FaceIndex || glyph.Y != first.Y))
				{
					break;
				}

				// The difference between the layout's position and the pen after the previous glyph, in thousandths of an em.
				double adjust = Math.Round((glyph.X - pen) * 1000.0 / emSize, 1);
				if (k > i && Math.Abs(adjust) >= 0.05)
				{
					this.content.Append("> ").Append(N(-adjust)).Append(" <");
				}

				this.content.Append(glyph.Glyph.ToString("X4", CultureInfo.InvariantCulture));
				(int start, int count) = sources[k];
				pdfFont.Use(glyph.Glyph, count > 0 && start + count <= chars.Length ? chars.Slice(start, count).ToString() : null);
				pen = glyph.X + (pdfFont.GetAdvance(glyph.Glyph) * emSize / pdfFont.UnitsPerEm);
			}

			this.content.Append(">] TJ\n");
			i = k;
		}

		this.content.Append("ET\n");
	}

	/// <inheritdoc/>
	public override void DrawImage(Graphics g, Image image, PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, ImageAttributes? attributes)
	{
		RectangleF source = RectangleF.FromLTRB(
			Math.Min(srcRect.Left, srcRect.Right),
			Math.Min(srcRect.Top, srcRect.Bottom),
			Math.Max(srcRect.Left, srcRect.Right),
			Math.Max(srcRect.Top, srcRect.Bottom));

		// The texels the source rectangle covers, inside the image.
		Rectangle texels = Rectangle.Intersect(
			Rectangle.FromLTRB((int)Math.Floor(source.Left), (int)Math.Floor(source.Top), (int)Math.Ceiling(source.Right), (int)Math.Ceiling(source.Bottom)),
			new Rectangle(0, 0, image.Width, image.Height));
		bool empty = texels.Width <= 0 || texels.Height <= 0;

		// Source pixels to world: the source rectangle maps to the destination parallelogram.
		Vector2 ul = new(upperLeft.X, upperLeft.Y), ur = new(upperRight.X, upperRight.Y), ll = new(lowerLeft.X, lowerLeft.Y);
		Vector2 ux = (ur - ul) / srcRect.Width, uy = (ll - ul) / srcRect.Height;
		Vector2 World(float x, float y) => ul + ((x - srcRect.X) * ux) + ((y - srcRect.Y) * uy);

		// A source rectangle larger than the image: the wrap mode says what the rest of the destination shows.
		if (attributes != null && (source.Left < -WrapTolerance || source.Top < -WrapTolerance
			|| source.Right > image.Width + WrapTolerance || source.Bottom > image.Height + WrapTolerance))
		{
			PathGeometry outside = new(FillRule.EvenOdd);
			AddParallelogram(outside, ul, ur, ll);
			if (attributes.WrapMode != WrapMode.Clamp)
			{
				if (!empty)
				{
					Vector2 origin = World(texels.Left, texels.Top);
					this.FillWithImageTiles(g, this.WriteImageTexels(image, texels, attributes), texels.Size, attributes.WrapMode, new Matrix3x2(ux.X, ux.Y, uy.X, uy.Y, origin.X, origin.Y), outside);
				}

				return;
			}

			if (attributes.WrapColor.A != 0)
			{
				RectangleF covered = RectangleF.Intersect(source, texels);
				if (!empty && covered.Width > 0 && covered.Height > 0)
				{
					AddParallelogram(outside, World(covered.Left, covered.Top), World(covered.Right, covered.Top), World(covered.Left, covered.Bottom));
				}

				using SolidBrush border = new(attributes.WrapColor);
				this.Fill(g, border, outside);
			}
		}

		if (empty)
		{
			return;
		}

		int imageId = this.WriteImageTexels(image, texels, attributes);
		Vector2 tl = World(texels.Left, texels.Top), tr = World(texels.Right, texels.Top), bl = World(texels.Left, texels.Bottom);

		this.BeginDraw(g);
		this.content.Append("q\n");
		this.AppendMatrix(g.GetWorldToDevice());

		// The image is drawn in the unit square, its first row at the top (8.9.4).
		Vector2 a = tr - tl, c = tl - bl;
		this.content.Append(N(a.X)).Append(' ').Append(N(a.Y)).Append(' ').Append(N(c.X)).Append(' ').Append(N(c.Y)).Append(' ')
			.Append(N(bl.X)).Append(' ').Append(N(bl.Y)).Append(" cm\n");
		this.content.Append('/').Append(this.XObjectName(imageId)).Append(" Do\nQ\n");
	}

	private static void AddParallelogram(PathGeometry path, Vector2 upperLeft, Vector2 upperRight, Vector2 lowerLeft)
	{
		Vector2 lowerRight = upperRight + lowerLeft - upperLeft;
		ReadOnlySpan<PointF> corners = [new(upperLeft.X, upperLeft.Y), new(upperRight.X, upperRight.Y), new(lowerRight.X, lowerRight.Y), new(lowerLeft.X, lowerLeft.Y)];
		path.AddPolygon(corners);
	}

	/// <summary>
	/// Draws the <paramref name="source"/> part of the active page of a loaded PDF document (in source pixels, the page
	/// at 96 dpi) as the page's form XObject, so that its text, fonts and transparency are kept.
	/// </summary>
	/// <param name="g">The graphics.</param>
	/// <param name="pdf">The PDF image.</param>
	/// <param name="sourceToWorld">Maps source pixels to world coordinates.</param>
	/// <param name="source">The visible part of the page in source pixels.</param>
	public void DrawPdfPage(Graphics g, PdfImage pdf, Matrix3x2 sourceToWorld, RectangleF source)
	{
		Engine.PdfPage page = pdf.GetActivePage();
		int formId = this.writer.Importer.ImportPage(page);
		string name = "Fm" + formId.ToString(CultureInfo.InvariantCulture);
		this.xObjects[name] = formId;

		// Default user space of the page -> display space (points, y down, rotated) -> source pixels -> device, in double
		// precision: the page is usually drawn at its own size, where rounding would move its edges by a fraction of a point.
		Matrix3x2 sourceToDevice = sourceToWorld * g.GetWorldToDevice();
		Engine.Matrix userToDevice = page.DisplayMatrix
			.Multiply(new Engine.Matrix(DeviceDpi / 72.0, 0, 0, DeviceDpi / 72.0, 0, 0))
			.Multiply(new Engine.Matrix(sourceToDevice.M11, sourceToDevice.M12, sourceToDevice.M21, sourceToDevice.M22, sourceToDevice.M31, sourceToDevice.M32));

		this.BeginDraw(g);
		this.content.Append("q\n");

		// The visible part as a clipping path in device space.
		Vector2 p0 = Vector2.Transform(new Vector2(source.Left, source.Top), sourceToDevice), p1 = Vector2.Transform(new Vector2(source.Right, source.Top), sourceToDevice);
		Vector2 p2 = Vector2.Transform(new Vector2(source.Right, source.Bottom), sourceToDevice), p3 = Vector2.Transform(new Vector2(source.Left, source.Bottom), sourceToDevice);
		this.content.Append(N(p0.X)).Append(' ').Append(N(p0.Y)).Append(" m ").Append(N(p1.X)).Append(' ').Append(N(p1.Y)).Append(" l ")
			.Append(N(p2.X)).Append(' ').Append(N(p2.Y)).Append(" l ").Append(N(p3.X)).Append(' ').Append(N(p3.Y)).Append(" l h W n\n");
		this.content.Append(Precise(userToDevice.A)).Append(' ').Append(Precise(userToDevice.B)).Append(' ').Append(Precise(userToDevice.C)).Append(' ')
			.Append(Precise(userToDevice.D)).Append(' ').Append(Precise(userToDevice.E)).Append(' ').Append(Precise(userToDevice.F)).Append(" cm\n");
		this.content.Append('/').Append(name).Append(" Do\nQ\n");
	}

	// ---------------------------------------------------------------- core

	/// <summary>Fills a path (world coordinates) with a brush, under an optional extra clip (world coordinates).</summary>
	private void Fill(Graphics g, Brush brush, PathGeometry path, string? worldClip = null)
	{
		if (path.Count == 0)
		{
			return;
		}

		if (brush is LinearGradientBrush linear && this.TryFillLinearGradient(g, linear, path, worldClip))
		{
			return;
		}

		if ((brush is HatchBrush || brush is TextureBrush) && this.TryFillPattern(g, brush, path, worldClip))
		{
			return;
		}

		if (brush is not SolidBrush solid)
		{
			this.FillRaster(g, brush, path, worldClip);
			return;
		}

		if (solid.Color.A == 0)
		{
			return;
		}

		this.BeginDraw(g);
		this.content.Append("q\n");
		this.AppendMatrix(g.GetWorldToDevice());
		if (worldClip != null)
		{
			this.content.Append(worldClip);
		}

		this.AppendFillColor(solid.Color);
		AppendPath(this.content, path);
		this.content.Append(path.FillRule == FillRule.EvenOdd ? "f*\nQ\n" : "f\nQ\n");
	}

	/// <summary>
	/// Fills a path with a linear gradient as an axial shading (8.7.4.5.3) painted with <c>sh</c> inside the path: the
	/// gradient runs along the x axis of brush space across the brush rectangle, and the brush transformation maps
	/// brush space to world space. Returns <see langword="false"/> (the caller draws a raster island) when the path
	/// reaches outside the gradient band (the wrap mode repeats it there), with gamma correction, or with colours of
	/// different alphas.
	/// </summary>
	private bool TryFillLinearGradient(Graphics g, LinearGradientBrush brush, PathGeometry path, string? worldClip)
	{
		if (brush.GammaCorrection)
		{
			return false;
		}

		RectangleF rect = brush.Rectangle;
		Matrix3x2 brushToWorld;
		using (Drawing2D.Matrix transform = brush.Transform)
		{
			brushToWorld = transform.MatrixElements;
		}

		if (!(rect.Width > 0) || !Matrix3x2.Invert(brushToWorld, out Matrix3x2 worldToBrush))
		{
			return false;
		}

		// The band [0, 1] must cover the path: outside it the wrap mode tiles the gradient.
		foreach (PointF p in path.Points)
		{
			float t = (Vector2.Transform(new Vector2(p.X, p.Y), worldToBrush).X - rect.X) / rect.Width;
			if (t < -0.001F || t > 1.001F || float.IsNaN(t))
			{
				return false;
			}
		}

		// The stops of the colour ramp.
		List<(float Position, Color Color)> stops = new();
		Color[] colors = brush.LinearColors;
		ColorBlend? interpolation = null;
		try
		{
			interpolation = brush.InterpolationColors;
		}
		catch (ArgumentException)
		{
		}

		if (interpolation is { Colors: { Length: >= 2 } ic, Positions: { } ip } && ic.Length == ip.Length)
		{
			for (int i = 0; i < ic.Length; i++)
			{
				stops.Add((ip[i], ic[i]));
			}
		}
		else
		{
			Blend blend = brush.Blend;
			float[] factors = blend.Factors, positions = blend.Positions;
			if (factors.Length < 2 || factors.Length != positions.Length)
			{
				factors = [0F, 1F];
				positions = [0F, 1F];
			}

			for (int i = 0; i < factors.Length; i++)
			{
				stops.Add((positions[i], Lerp(colors[0], colors[1], factors[i])));
			}
		}

		byte alpha = stops[0].Color.A;
		if (stops.Any(s => s.Color.A != alpha))
		{
			return false;
		}

		if (alpha == 0)
		{
			return true;
		}

		int shadingId = this.writer.Allocate();
		string name = "Sh" + shadingId.ToString(CultureInfo.InvariantCulture);
		this.shadings[name] = shadingId;
		this.writer.WriteObject(
			shadingId,
			"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [" + N(rect.Left) + " 0 " + N(rect.Right) + " 0] /Function " + RampFunction(stops) + " /Extend [true true] >>");

		this.BeginDraw(g);
		this.content.Append("q\n");
		this.AppendMatrix(g.GetWorldToDevice());
		if (worldClip != null)
		{
			this.content.Append(worldClip);
		}

		AppendPath(this.content, path);
		this.content.Append(path.FillRule == FillRule.EvenOdd ? "W* n\n" : "W n\n");
		this.AppendAlpha(alpha, fill: true);
		this.AppendMatrix(brushToWorld);
		this.content.Append('/').Append(name).Append(" sh\nQ\n");
		return true;

		static Color Lerp(Color a, Color b, float f)
		{
			f = Math.Max(0, Math.Min(1, f));
			return Color.FromArgb(
				(int)Math.Round(a.A + ((b.A - a.A) * f)),
				(int)Math.Round(a.R + ((b.R - a.R) * f)),
				(int)Math.Round(a.G + ((b.G - a.G) * f)),
				(int)Math.Round(a.B + ((b.B - a.B) * f)));
		}
	}

	/// <summary>
	/// Fills a path with a hatch or texture brush as a coloured tiling pattern (8.7.3.2) whose cell is an image: the
	/// 8x8 pixels of a hatch, anchored at the rendering origin in device space as GDI+ draws them, or the texels of a
	/// texture under the brush and world transformations. Returns <see langword="false"/> (the caller draws a raster
	/// island) for textures with image attributes or a wrap mode other than tile.
	/// </summary>
	private bool TryFillPattern(Graphics g, Brush brush, PathGeometry path, string? worldClip)
	{
		// Device pixels (y down) to the default space of the page (points, y up): the space of the pattern matrix.
		double k = 72.0 / DeviceDpi;
		Matrix3x2 deviceToDefault = new((float)k, 0, 0, (float)-k, 0, (float)this.heightPoints);
		Matrix3x2 patternToDefault;
		string cellKey, cellResources, cellContent;
		int cellWidth, cellHeight;
		if (brush is HatchBrush hatch)
		{
			Point origin = g.RenderingOrigin;
			patternToDefault = Matrix3x2.CreateTranslation(origin.X, origin.Y) * deviceToDefault;
			cellWidth = cellHeight = 8;
			cellKey = "H" + ((int)hatch.HatchStyle).ToString(CultureInfo.InvariantCulture) + "," + hatch.ForegroundColor.ToArgb().ToString(CultureInfo.InvariantCulture)
				+ "," + hatch.BackgroundColor.ToArgb().ToString(CultureInfo.InvariantCulture);
			(cellResources, cellContent) = HatchCell(hatch);
		}
		else
		{
			TextureBrush texture = (TextureBrush)brush;
			if (texture.WrapMode != WrapMode.Tile || texture.ImageAttributes != null)
			{
				return false;
			}

			Image image = texture.Image;
			RectangleF dst = texture.DestinationRectangle;
			Rectangle src = dst.Width > 0 && dst.Height > 0
				? Rectangle.Intersect(new Rectangle((int)dst.X, (int)dst.Y, (int)dst.Width, (int)dst.Height), new Rectangle(0, 0, image.Width, image.Height))
				: new Rectangle(0, 0, image.Width, image.Height);
			if (src.Width <= 0 || src.Height <= 0)
			{
				return false;
			}

			Matrix3x2 brushToWorld;
			using (Drawing2D.Matrix transform = texture.Transform)
			{
				brushToWorld = transform.MatrixElements;
			}

			if (!Matrix3x2.Invert(brushToWorld, out _))
			{
				return true;
			}

			patternToDefault = brushToWorld * g.GetWorldToDevice() * deviceToDefault;
			cellWidth = src.Width;
			cellHeight = src.Height;
			if (!this.textureImages.TryGetValue((image, src), out int imageId))
			{
				imageId = this.WriteImageTexels(image, src, null);
				this.textureImages[(image, src)] = imageId;
			}

			string w = cellWidth.ToString(CultureInfo.InvariantCulture), h = cellHeight.ToString(CultureInfo.InvariantCulture);
			cellKey = "T" + imageId.ToString(CultureInfo.InvariantCulture);
			cellResources = "<< /XObject << /T " + PdfObjectWriter.Reference(imageId) + " >> >>";
			cellContent = w + " 0 0 -" + h + " 0 " + h + " cm /T Do\n";
		}

		this.FillWithPattern(g, cellKey, new Size(cellWidth, cellHeight), cellResources, cellContent, patternToDefault, path, worldClip);
		return true;
	}

	/// <summary>
	/// Fills a path with copies of an image, as a tiling pattern whose cell holds the image once, or with its mirrored
	/// copies for the wrap modes that flip.
	/// </summary>
	/// <param name="g">The graphics.</param>
	/// <param name="imageId">The image XObject.</param>
	/// <param name="size">The size of one copy in texels.</param>
	/// <param name="wrap">The wrap mode, not <see cref="WrapMode.Clamp"/>.</param>
	/// <param name="tileToWorld">Texels, from the upper left corner of the copy that isn't mirrored, to world coordinates.</param>
	/// <param name="path">The path to fill, in world coordinates.</param>
	private void FillWithImageTiles(Graphics g, int imageId, Size size, WrapMode wrap, Matrix3x2 tileToWorld, PathGeometry path)
	{
		bool flipX = wrap is WrapMode.TileFlipX or WrapMode.TileFlipXY, flipY = wrap is WrapMode.TileFlipY or WrapMode.TileFlipXY;
		StringBuilder cell = new();
		for (int row = 0; row < (flipY ? 2 : 1); row++)
		{
			for (int column = 0; column < (flipX ? 2 : 1); column++)
			{
				// The unit square of the image has its first row at the top (8.9.4), the cell has y down.
				int a = column == 0 ? size.Width : -size.Width, d = row == 0 ? -size.Height : size.Height;
				cell.Append("q ").Append(N(a)).Append(" 0 0 ").Append(N(d)).Append(' ')
					.Append(N(column * 2 * size.Width)).Append(' ').Append(N(size.Height)).Append(" cm /T Do Q\n");
			}
		}

		double k = 72.0 / DeviceDpi;
		Matrix3x2 deviceToDefault = new((float)k, 0, 0, (float)-k, 0, (float)this.heightPoints);
		this.FillWithPattern(
			g,
			"I" + imageId.ToString(CultureInfo.InvariantCulture) + "," + ((int)wrap).ToString(CultureInfo.InvariantCulture),
			new Size(flipX ? 2 * size.Width : size.Width, flipY ? 2 * size.Height : size.Height),
			"<< /XObject << /T " + PdfObjectWriter.Reference(imageId) + " >> >>",
			cell.ToString(),
			tileToWorld * g.GetWorldToDevice() * deviceToDefault,
			path,
			null);
	}

	/// <summary>Fills a path with a coloured tiling pattern, written once for equal cells and matrices.</summary>
	private void FillWithPattern(Graphics g, string cellKey, Size cellSize, string cellResources, string cellContent, Matrix3x2 patternToDefault, PathGeometry path, string? worldClip)
	{
		string matrix = "[" + N(patternToDefault.M11) + " " + N(patternToDefault.M12) + " " + N(patternToDefault.M21) + " " + N(patternToDefault.M22) + " "
			+ N(patternToDefault.M31) + " " + N(patternToDefault.M32) + "]";
		string patternKey = cellKey + matrix;
		if (!this.patternKeys.TryGetValue(patternKey, out string? patternName))
		{
			int patternId = this.writer.Allocate();
			patternName = "P" + patternId.ToString(CultureInfo.InvariantCulture);
			this.patterns[patternName] = patternId;
			this.patternKeys[patternKey] = patternName;
			string w = cellSize.Width.ToString(CultureInfo.InvariantCulture), h = cellSize.Height.ToString(CultureInfo.InvariantCulture);
			string entries = "/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 " + w + " " + h + "] /XStep " + w + " /YStep " + h
				+ " /Matrix " + matrix + " /Resources " + cellResources;
			this.writer.WriteStream(patternId, entries, Encoding.ASCII.GetBytes(cellContent));
		}

		this.BeginDraw(g);
		this.content.Append("q\n");
		this.AppendMatrix(g.GetWorldToDevice());
		if (worldClip != null)
		{
			this.content.Append(worldClip);
		}

		this.content.Append("/Pattern cs /").Append(patternName).Append(" scn\n");
		AppendPath(this.content, path);
		this.content.Append(path.FillRule == FillRule.EvenOdd ? "f*\nQ\n" : "f\nQ\n");
	}

	/// <summary>
	/// Returns the resources and the content of the 8x8 cell of a hatch in device pixels (y down): the cell as the
	/// raster backend paints it, written as one rectangle per run of equal pixels in a row, so the pattern stays sharp
	/// at any zoom.
	/// </summary>
	private static (string Resources, string Content) HatchCell(HatchBrush hatch)
	{
		using Bitmap cell = new(8, 8, PixelFormat.Format32bppArgb);
		using (Graphics raster = Graphics.FromImage(cell))
		{
			raster.FillRectangle(hatch, 0, 0, 8, 8);
		}

		StringBuilder content = new();
		SortedSet<byte> alphas = new();
		int previous = -1;
		for (int y = 0; y < 8; y++)
		{
			for (int x = 0; x < 8;)
			{
				Color color = cell.GetPixel(x, y);
				int run = 1;
				while (x + run < 8 && cell.GetPixel(x + run, y).ToArgb() == color.ToArgb())
				{
					run++;
				}

				if (color.A != 0)
				{
					if (color.ToArgb() != previous)
					{
						if (color.A != 0xFF)
						{
							alphas.Add(color.A);
						}

						content.Append("/A").Append(color.A.ToString(CultureInfo.InvariantCulture)).Append(" gs ")
							.Append(N(color.R / 255.0)).Append(' ').Append(N(color.G / 255.0)).Append(' ').Append(N(color.B / 255.0)).Append(" rg\n");
						previous = color.ToArgb();
					}

					content.Append(x.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(y.ToString(CultureInfo.InvariantCulture)).Append(' ')
						.Append(run.ToString(CultureInfo.InvariantCulture)).Append(" 1 re f\n");
				}

				x += run;
			}
		}

		alphas.Add(0xFF);
		StringBuilder resources = new("<< /ExtGState <<");
		foreach (byte a in alphas)
		{
			resources.Append(" /A").Append(a.ToString(CultureInfo.InvariantCulture)).Append(" << /ca ").Append(N(a / 255.0)).Append(" >>");
		}

		return (resources.Append(" >> >>").ToString(), content.ToString());
	}

	/// <summary>
	/// Returns the function of a colour ramp: an exponential interpolation (type 2, 7.10.3) between two stops, or a
	/// stitching function (type 3, 7.10.4) of one per segment.
	/// </summary>
	private static string RampFunction(List<(float Position, Color Color)> stops)
	{
		static string Rgb(Color c) => "[" + N(c.R / 255.0) + " " + N(c.G / 255.0) + " " + N(c.B / 255.0) + "]";
		static string Segment(Color a, Color b) => "<< /FunctionType 2 /Domain [0 1] /C0 " + Rgb(a) + " /C1 " + Rgb(b) + " /N 1 >>";

		// Positions clamped to [0, 1], increasing; zero-length segments dropped (a hard step keeps both colours).
		List<(float Position, Color Color)> ramp = new();
		foreach ((float position, Color color) in stops)
		{
			float p = Math.Max(0, Math.Min(1, position));
			if (ramp.Count > 0 && p < ramp[^1].Position)
			{
				p = ramp[^1].Position;
			}

			ramp.Add((p, color));
		}

		if (ramp[0].Position > 0)
		{
			ramp.Insert(0, (0, ramp[0].Color));
		}

		if (ramp[^1].Position < 1)
		{
			ramp.Add((1, ramp[^1].Color));
		}

		List<(float Start, float End, Color A, Color B)> segments = new();
		for (int i = 1; i < ramp.Count; i++)
		{
			if (ramp[i].Position > ramp[i - 1].Position)
			{
				segments.Add((ramp[i - 1].Position, ramp[i].Position, ramp[i - 1].Color, ramp[i].Color));
			}
		}

		if (segments.Count == 0)
		{
			return Segment(ramp[^1].Color, ramp[^1].Color);
		}

		if (segments.Count == 1)
		{
			return Segment(segments[0].A, segments[0].B);
		}

		StringBuilder functions = new(), bounds = new(), encode = new();
		for (int i = 0; i < segments.Count; i++)
		{
			functions.Append(Segment(segments[i].A, segments[i].B)).Append(' ');
			encode.Append("0 1 ");
			if (i > 0)
			{
				bounds.Append(N(segments[i].Start)).Append(' ');
			}
		}

		return "<< /FunctionType 3 /Domain [0 1] /Functions [" + functions.ToString().TrimEnd() + "] /Bounds [" + bounds.ToString().TrimEnd()
			+ "] /Encode [" + encode.ToString().TrimEnd() + "] >>";
	}

	/// <summary>Strokes a path (world coordinates) with a pen: natively when PDF has the pen's geometry, otherwise its widened outline is filled.</summary>
	private void Stroke(Graphics g, Pen pen, PathGeometry path)
	{
		if (path.Count == 0)
		{
			return;
		}

		Matrix3x2 worldToDevice = g.GetWorldToDevice();
		if (pen.StrokeBrush is not SolidBrush solid || !TryGetStrokeOperators(pen, worldToDevice, out string? operators))
		{
			// The outline of the stroke, filled with the pen's brush.
			using GraphicsPath outline = new(path.Points.ToArray(), path.Types.ToArray());
			using (Matrix toDevice = new(worldToDevice))
			using (Matrix toWorld = new(Invert(worldToDevice)))
			{
				// Widen in device space, so a thin pen keeps its one-pixel minimum, then map back.
				outline.Transform(toDevice);
				using Pen devicePen = (Pen)pen.Clone();
				devicePen.ScaleTransform(DeviceScale(worldToDevice), DeviceScale(worldToDevice), MatrixOrder.Append);
				outline.Widen(devicePen);
				outline.Transform(toWorld);
			}

			PathGeometry widened = outline.ToGeometry();
			widened.FillRule = FillRule.NonZero;
			this.Fill(g, pen.StrokeBrush, widened);
			return;
		}

		if (solid.Color.A == 0)
		{
			return;
		}

		this.BeginDraw(g);
		this.content.Append("q\n");
		this.AppendMatrix(worldToDevice);
		this.content.Append(operators);
		this.AppendStrokeColor(solid.Color);
		AppendPath(this.content, path);
		this.content.Append("S\nQ\n");
	}

	/// <summary>
	/// Fills a path with a brush PDF does not have natively: the shape is rasterized with the brush at
	/// <see cref="IslandScale"/> times the device resolution and drawn clipped by the path's vector outline.
	/// </summary>
	private void FillRaster(Graphics g, Brush brush, PathGeometry path, string? worldClip)
	{
		Matrix3x2 worldToDevice = g.GetWorldToDevice();
		if (!Matrix3x2.Invert(worldToDevice, out Matrix3x2 deviceToWorld))
		{
			return;
		}

		RectangleF deviceBounds = TransformBounds(path.GetBounds(), worldToDevice);
		deviceBounds.Intersect(new RectangleF(PointF.Empty, this.DeviceSize));
		if (deviceBounds.Width <= 0 || deviceBounds.Height <= 0)
		{
			return;
		}

		Rectangle island = Rectangle.FromLTRB(
			(int)Math.Floor(deviceBounds.Left),
			(int)Math.Floor(deviceBounds.Top),
			(int)Math.Ceiling(deviceBounds.Right),
			(int)Math.Ceiling(deviceBounds.Bottom));
		float scale = IslandScale;
		if ((long)(island.Width * scale) * (long)(island.Height * scale) > MaxIslandPixels)
		{
			scale = (float)Math.Sqrt(MaxIslandPixels / ((double)island.Width * island.Height));
		}

		int pixelWidth = Math.Max(1, (int)Math.Ceiling(island.Width * scale));
		int pixelHeight = Math.Max(1, (int)Math.Ceiling(island.Height * scale));
		using Bitmap bitmap = new(pixelWidth, pixelHeight, PixelFormat.Format32bppArgb);
		using (Graphics raster = Graphics.FromImage(bitmap))
		using (GraphicsPath shape = new(path.Points.ToArray(), path.Types.ToArray(), path.FillRule == FillRule.EvenOdd ? FillMode.Alternate : FillMode.Winding))
		{
			raster.SmoothingMode = SmoothingMode.AntiAlias;
			raster.PageUnit = GraphicsUnit.Pixel;
			raster.Transform = new Matrix(worldToDevice * Matrix3x2.CreateTranslation(-island.X, -island.Y) * Matrix3x2.CreateScale(scale));
			raster.FillPath(brush, shape);
		}

		int imageId = PdfRasterPage.WriteImage(this.writer, bitmap.Raster, null);

		this.BeginDraw(g);
		this.content.Append("q\n");
		this.AppendMatrix(worldToDevice);
		if (worldClip != null)
		{
			this.content.Append(worldClip);
		}

		AppendPath(this.content, path);
		this.content.Append(path.FillRule == FillRule.EvenOdd ? "W* n\n" : "W n\n");
		this.AppendMatrix(deviceToWorld);
		float w = pixelWidth / scale, h = pixelHeight / scale;
		this.content.Append(N(w)).Append(" 0 0 ").Append(N(-h)).Append(' ').Append(N(island.X)).Append(' ').Append(N(island.Y + h)).Append(" cm\n");
		this.content.Append('/').Append(this.XObjectName(imageId)).Append(" Do\nQ\n");
	}

	/// <summary>Writes the texels of an image (with its attributes applied) as an image XObject.</summary>
	private int WriteImageTexels(Image image, Rectangle texels, ImageAttributes? attributes)
	{
		if (attributes == null && texels.X == 0 && texels.Y == 0 && texels.Width == image.Width && texels.Height == image.Height
			&& image is not Metafile && image is not Svg.SvgImage && image.TryCopyUndecodedJpeg() is { } jpeg)
		{
			return PdfJpegPage.WriteImage(this.writer, jpeg.File, jpeg.Header);
		}

		PixelBuffer pixels;
		if (attributes != null || image is Metafile || image is Svg.SvgImage)
		{
			using Bitmap adjusted = new(texels.Width, texels.Height, PixelFormat.Format32bppArgb);
			using (Graphics raster = Graphics.FromImage(adjusted))
			{
				raster.DrawImage(image, new Rectangle(0, 0, texels.Width, texels.Height), texels.X, texels.Y, texels.Width, texels.Height, GraphicsUnit.Pixel, attributes);
			}

			pixels = adjusted.Raster.Clone();
		}
		else
		{
			PixelBuffer raster = image.Raster;
			pixels = texels.X == 0 && texels.Y == 0 && texels.Width == raster.Width && texels.Height == raster.Height
				? raster
				: PixelOperations.Clone(raster, texels, raster.Layout);
		}

		return PdfRasterPage.WriteImage(this.writer, pixels, null);
	}

	// ---------------------------------------------------------------- state

	/// <summary>Brings the clip of the content up to the clip of the graphics before a drawing call.</summary>
	private void BeginDraw(Graphics g)
	{
		Region clip = g.EffectiveClip;
		if (!ReferenceEquals(clip.Node, this.lastClipNode))
		{
			// The nodes never change, and most drawings have the clip of the one before.
			this.lastClip = this.ClipOperators(clip, Matrix3x2.Identity) ?? string.Empty;
			this.lastClipNode = clip.Node;
		}

		this.SetClip(this.lastClip);
	}

	private void SetClip(string clip)
	{
		if (clip == this.currentClip)
		{
			return;
		}

		if (this.currentClip.Length > 0)
		{
			this.content.Append("Q\n");
		}

		if (clip.Length > 0)
		{
			this.content.Append("q\n").Append(clip);
		}

		this.currentClip = clip;
	}

	/// <summary>Returns the scans of a region on the page, <see cref="RegionScale"/> to a device pixel.</summary>
	/// <param name="region">The region.</param>
	/// <param name="toDevice">Maps the region to device space.</param>
	private static ScanRegion FineScans(Region region, in Matrix3x2 toDevice)
	{
		using Region fine = region.Clone();
		fine.Transform(toDevice * Matrix3x2.CreateScale(RegionScale));
		return fine.GetScans(0.5F, null);
	}

	/// <summary>
	/// Returns the clipping operators of a region in its own coordinates: rectangles and paths as clipping paths, an
	/// intersection as both, a part taken out as the page with a hole, other combinations as the rectangles of their
	/// scans; <see langword="null"/> for an infinite region.
	/// </summary>
	/// <param name="region">The region.</param>
	/// <param name="toDevice">Maps the region to device space.</param>
	private string? ClipOperators(Region region, in Matrix3x2 toDevice)
	{
		if (region.IsInfiniteNode)
		{
			return null;
		}

		if (!Matrix3x2.Invert(toDevice, out Matrix3x2 inverse))
		{
			return NoArea;
		}

		SizeF size = this.DeviceSize;
		RectangleF page = TransformBounds(new RectangleF(-1, -1, size.Width + 2, size.Height + 2), inverse);
		StringBuilder text = new();
		if (AppendClip(text, region.Node, page))
		{
			return text.ToString();
		}

		text.Clear();
		Rectangle visible = new(0, 0, (int)Math.Ceiling(size.Width * RegionScale), (int)Math.Ceiling(size.Height * RegionScale));
		Matrix3x2 back = Matrix3x2.CreateScale(1F / RegionScale) * inverse;
		foreach (Rectangle r in FineScans(region, toDevice).Intersect(visible).GetRegionScans())
		{
			if (back.M12 == 0 && back.M21 == 0)
			{
				AppendRectangle(text, TransformBounds(r, back));
				continue;
			}

			Vector2 a = Vector2.Transform(new Vector2(r.Left, r.Top), back), b = Vector2.Transform(new Vector2(r.Right, r.Top), back);
			Vector2 c = Vector2.Transform(new Vector2(r.Right, r.Bottom), back), d = Vector2.Transform(new Vector2(r.Left, r.Bottom), back);
			text.Append(N(a.X)).Append(' ').Append(N(a.Y)).Append(" m ").Append(N(b.X)).Append(' ').Append(N(b.Y)).Append(" l ")
				.Append(N(c.X)).Append(' ').Append(N(c.Y)).Append(" l ").Append(N(d.X)).Append(' ').Append(N(d.Y)).Append(" l h\n");
		}

		return text.Length == 0 ? NoArea : text.Append("W n\n").ToString();
	}

	private static void AppendRectangle(StringBuilder text, RectangleF r)
		=> text.Append(N(r.X)).Append(' ').Append(N(r.Y)).Append(' ').Append(N(r.Width)).Append(' ').Append(N(r.Height)).Append(" re\n");

	/// <summary>Appends the clip to a region; <see langword="false"/> when clipping paths can't say it.</summary>
	private static bool AppendClip(StringBuilder text, RegionNode node, RectangleF page)
	{
		switch (node)
		{
			case InfiniteRegionNode:
				return true;
			case EmptyRegionNode:
				text.Append(NoArea);
				return true;
			case RectRegionNode rect:
				text.Append(N(rect.Rect.X)).Append(' ').Append(N(rect.Rect.Y)).Append(' ').Append(N(rect.Rect.Width)).Append(' ').Append(N(rect.Rect.Height)).Append(" re W n\n");
				return true;
			case PathRegionNode path:
				if (path.Path.Count == 0)
				{
					text.Append(NoArea);
					return true;
				}

				AppendPath(text, path.Path);
				text.Append(path.Path.FillRule == FillRule.EvenOdd ? "W* n\n" : "W n\n");
				return true;
			case CombineRegionNode { Mode: EngineCombineMode.Intersect } combine:
				return AppendClip(text, combine.Left, page) && AppendClip(text, combine.Right, page);
			case CombineRegionNode { Mode: EngineCombineMode.Exclude } exclude:
				return AppendClip(text, exclude.Left, page) && AppendClipOutside(text, exclude.Right, page);
			case CombineRegionNode { Mode: EngineCombineMode.Complement } complement:
				return AppendClip(text, complement.Right, page) && AppendClipOutside(text, complement.Left, page);
			case CombineRegionNode { Mode: EngineCombineMode.Replace } replace:
				return AppendClip(text, replace.Right, page);
			default:
				return false;
		}
	}

	/// <summary>
	/// Appends the clip to everything outside a region: with the even-odd rule, the page and the shape in one path leave
	/// the shape out. That holds for rectangles and for paths that are filled with that rule themselves.
	/// </summary>
	private static bool AppendClipOutside(StringBuilder text, RegionNode node, RectangleF page)
	{
		switch (node)
		{
			case InfiniteRegionNode:
				text.Append(NoArea);
				return true;
			case EmptyRegionNode:
			case RectRegionNode { Rect: { Width: <= 0 } or { Height: <= 0 } }:
			case PathRegionNode { Path.Count: 0 }:
				return true;
			case RectRegionNode rect:
				AppendRectangle(text, page);
				AppendRectangle(text, rect.Rect);
				text.Append("W* n\n");
				return true;
			case PathRegionNode { Path.FillRule: FillRule.EvenOdd } path:
				AppendRectangle(text, page);
				AppendPath(text, path.Path);
				text.Append("W* n\n");
				return true;
			case CombineRegionNode { Mode: EngineCombineMode.Union } union:
				return AppendClipOutside(text, union.Left, page) && AppendClipOutside(text, union.Right, page);
			default:
				return false;
		}
	}

	private static bool TryGetStrokeOperators(Pen pen, in Matrix3x2 worldToDevice, out string? operators)
	{
		operators = null;
		if (pen.CompoundArray.Length > 0 || pen.Alignment != PenAlignment.Center || !pen.Transform.IsIdentity
			|| pen.StartCap != pen.EndCap)
		{
			return false;
		}

		int cap;
		switch (pen.StartCap)
		{
			case LineCap.Flat:
				cap = 0;
				break;
			case LineCap.Round:
				cap = 1;
				break;
			case LineCap.Square:
				cap = 2;
				break;
			default:
				return false;
		}

		bool dashed = pen.DashStyle != DashStyle.Solid;
		if (dashed && pen.DashCap != (cap == 1 ? DashCap.Round : DashCap.Flat))
		{
			return false;
		}

		int join = pen.LineJoin switch
		{
			LineJoin.Round => 1,
			LineJoin.Bevel => 2,
			_ => 0,
		};

		// GDI+ draws a pen thinner than a device pixel one pixel wide.
		float width = pen.Width;
		float deviceScale = DeviceScale(worldToDevice);
		if (deviceScale > 0 && width * deviceScale < 1F)
		{
			width = 1F / deviceScale;
		}

		StringBuilder text = new();
		text.Append(N(width)).Append(" w ").Append(cap.ToString(CultureInfo.InvariantCulture)).Append(" J ")
			.Append(join.ToString(CultureInfo.InvariantCulture)).Append(" j ");
		if (join == 0)
		{
			text.Append(N(Math.Max(1F, pen.MiterLimit))).Append(" M ");
		}

		if (dashed)
		{
			float[] pattern = pen.DashPattern;
			text.Append('[');
			for (int i = 0; i < pattern.Length; i++)
			{
				if (i > 0)
				{
					text.Append(' ');
				}

				text.Append(N(pattern[i] * width));
			}

			text.Append("] ").Append(N(pen.DashOffset * width)).Append(" d");
		}

		operators = text.Append('\n').ToString();
		return true;
	}

	private static float DeviceScale(in Matrix3x2 m) => (float)Math.Sqrt(Math.Abs(m.GetDeterminant()));

	private static Matrix3x2 Invert(in Matrix3x2 m) => Matrix3x2.Invert(m, out Matrix3x2 inverse) ? inverse : Matrix3x2.Identity;

	private static RectangleF TransformBounds(RectangleF rect, in Matrix3x2 m)
	{
		Vector2 a = Vector2.Transform(new Vector2(rect.Left, rect.Top), m);
		Vector2 b = Vector2.Transform(new Vector2(rect.Right, rect.Top), m);
		Vector2 c = Vector2.Transform(new Vector2(rect.Left, rect.Bottom), m);
		Vector2 d = Vector2.Transform(new Vector2(rect.Right, rect.Bottom), m);
		float left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)), right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
		float top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)), bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
		return RectangleF.FromLTRB(left, top, right, bottom);
	}

	/// <summary>Appends a path in PDF syntax (8.5.2): GDI+ point types to m, l, c and h.</summary>
	private static void AppendPath(StringBuilder text, PathGeometry path)
	{
		ReadOnlySpan<PointF> points = path.Points;
		ReadOnlySpan<byte> types = path.Types;
		for (int i = 0; i < points.Length; i++)
		{
			byte type = types[i];
			switch (type & 0x07)
			{
				case 0:
					text.Append(N(points[i].X)).Append(' ').Append(N(points[i].Y)).Append(" m\n");
					break;
				case 3 when i + 2 < points.Length:
					text.Append(N(points[i].X)).Append(' ').Append(N(points[i].Y)).Append(' ')
						.Append(N(points[i + 1].X)).Append(' ').Append(N(points[i + 1].Y)).Append(' ')
						.Append(N(points[i + 2].X)).Append(' ').Append(N(points[i + 2].Y)).Append(" c\n");
					i += 2;
					type = types[i];
					break;
				default:
					text.Append(N(points[i].X)).Append(' ').Append(N(points[i].Y)).Append(" l\n");
					break;
			}

			if ((type & 0x80) != 0)
			{
				text.Append("h\n");
			}
		}
	}

	private static string N(double value) => PdfObjectWriter.Number(value);

	private static string Precise(double value)
	{
		string text = Math.Round(value, 6).ToString("0.######", CultureInfo.InvariantCulture);
		return text == "-0" ? "0" : text;
	}

	private void AppendMatrix(in Matrix3x2 m)
	{
		if (m.IsIdentity)
		{
			return;
		}

		this.content.Append(N(m.M11)).Append(' ').Append(N(m.M12)).Append(' ').Append(N(m.M21)).Append(' ')
			.Append(N(m.M22)).Append(' ').Append(N(m.M31)).Append(' ').Append(N(m.M32)).Append(" cm\n");
	}

	private void AppendFillColor(Color color)
	{
		this.AppendAlpha(color.A, fill: true);
		this.content.Append(N(color.R / 255.0)).Append(' ').Append(N(color.G / 255.0)).Append(' ').Append(N(color.B / 255.0)).Append(" rg\n");
	}

	private void AppendStrokeColor(Color color)
	{
		this.AppendAlpha(color.A, fill: false);
		this.content.Append(N(color.R / 255.0)).Append(' ').Append(N(color.G / 255.0)).Append(' ').Append(N(color.B / 255.0)).Append(" RG\n");
	}

	private void AppendAlpha(byte alpha, bool fill)
	{
		if (alpha == 0xFF)
		{
			return;
		}

		string name = (fill ? "Fa" : "Sa") + alpha.ToString(CultureInfo.InvariantCulture);
		if (!this.extGStates.ContainsKey(name))
		{
			this.extGStates[name] = "<< " + (fill ? "/ca " : "/CA ") + N(alpha / 255.0) + " >>";
		}

		this.content.Append('/').Append(name).Append(" gs\n");
	}

	private string XObjectName(int id)
	{
		string name = "Im" + id.ToString(CultureInfo.InvariantCulture);
		this.xObjects[name] = id;
		return name;
	}
}
