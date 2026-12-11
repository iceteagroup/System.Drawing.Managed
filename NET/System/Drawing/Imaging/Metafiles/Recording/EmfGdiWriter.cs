// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.InteropServices;
using PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode;

namespace System.Drawing.Imaging.Metafiles.Recording;

/// <summary>
/// Writes the drawing of a recording <see cref="Graphics"/> as plain EMF records ([MS-EMF]): the GDI records that
/// GDI's PlayEnhMetaFile plays, for <see cref="EmfType.EmfOnly"/> metafiles, the fallback of
/// <see cref="EmfType.EmfPlusDual"/> metafiles and the vector pages of the Windows printing backend.
/// </summary>
/// <remarks>
/// <para>
/// Every drawing is written in the pixels of the reference device, after the world and page transformations of the
/// graphics, with a quarter of a pixel of precision (MM_ANISOTROPIC: a window four times the viewport):
/// </para>
/// <list type="bullet">
/// <item>fills as polygons or paths (BeginPath, PolyBezierTo16, FillPath) with a solid or 8 x 8 DIB pattern brush (hatch
/// brushes); other opaque brushes (gradients, tiled textures) as a raster of the brush clipped to the path;</item>
/// <item>strokes as the outline SDM computes for the pen (widths, joins, caps, dashes, compound pens), filled, and
/// hairlines as cosmetic pens;</item>
/// <item>text as the filled outlines of the glyphs;</item>
/// <item>opaque images drawn upright as EMR_STRETCHDIBITS, and on a printed page also an image with an alpha channel
/// drawn where nothing was drawn before (its pixels over white, which is exact on white paper); other images as a raster
/// clipped to their parallelogram;</item>
/// <item>the clip as a device region (EMR_EXTSELECTCLIPRGN) before each drawing that changes it.</item>
/// </list>
/// <para>
/// GDI has no antialiasing (the edges are the printer's) and no transparency: a drawing with translucent colours is
/// written as an EMR_ALPHABLEND of its raster and marks the recording <see cref="NeedsRaster"/>, so that a printing
/// backend can print the page as a raster instead (printer drivers do not all blend).
/// </para>
/// </remarks>
internal sealed class EmfGdiWriter
{
	/// <summary>Logical units per device pixel (the window is this many times the viewport).</summary>
	public const int Scale = 4;

	private const int BrushSlot = 1;
	private const int PenSlot = 2;
	private const uint NullBrush = 0x80000005;
	private const uint NullPen = 0x80000008;
	private const uint WhiteBrush = 0x80000000;
	private const int RgnAnd = 1;
	private const int RgnCopy = 5;
	private const uint SrcCopy = 0x00CC0020;
	private const long MaxPatchPixels = 4L << 20;

	private readonly EmfPlusBuffer records = new(4096);
	private readonly MetafileReferenceDevice device;
	private readonly bool whitePage;
	private readonly List<RectangleF> drawn = [];
	private int stretchMode = 4;
	private int createdSlots;
	private byte[]? clipData;
	private bool clipSet;
	private int recordCount;
	private RectangleF bounds;
	private bool hasBounds;

	/// <summary>
	/// Initializes a new instance of the <see cref="EmfGdiWriter"/> class and writes the setup records: the mapping
	/// mode, the fill mode, the stretch mode and a transparent background.
	/// </summary>
	/// <param name="device">The reference device.</param>
	/// <param name="whitePage">Whether the drawing lands on white paper: <see cref="Graphics.Clear"/> with a
	/// translucent colour is the colour over white.</param>
	public EmfGdiWriter(MetafileReferenceDevice device, bool whitePage)
	{
		this.device = device;
		this.whitePage = whitePage;
		this.U32Record(EmfRecordKind.SetMapMode, 8); // MM_ANISOTROPIC
		this.SizeRecord(EmfRecordKind.SetWindowExtEx, device.Width * Scale, device.Height * Scale);
		this.SizeRecord(EmfRecordKind.SetViewportExtEx, device.Width, device.Height);
		this.U32Record(EmfRecordKind.SetBkMode, 1); // TRANSPARENT
		this.U32Record(EmfRecordKind.SetStretchBltMode, 4); // HALFTONE
		this.U32Record(EmfRecordKind.SetPolyFillMode, 2); // WINDING
	}

	/// <summary>The EMF record types written ([MS-EMF] 2.1.1).</summary>
	private enum EmfRecordKind : uint
	{
		PolyBezierTo16 = 88,
		PolylineTo16 = 89,
		PolyPolygon16 = 91,
		PolyPolyline16 = 90,
		SetWindowExtEx = 9,
		SetViewportExtEx = 11,
		SetBkMode = 18,
		SetPolyFillMode = 19,
		SetStretchBltMode = 21,
		MoveToEx = 27,
		SaveDC = 33,
		RestoreDC = 34,
		SelectObject = 37,
		CreateBrushIndirect = 39,
		DeleteObject = 40,
		SetMapMode = 17,
		BeginPath = 59,
		EndPath = 60,
		CloseFigure = 61,
		FillPath = 62,
		StrokePath = 64,
		SelectClipPath = 67,
		ExtSelectClipRgn = 75,
		StretchDIBits = 81,
		PolyBezierTo = 5,
		PolylineTo = 6,
		PolyPolygon = 8,
		PolyPolyline = 7,
		CreateDIBPatternBrushPt = 94,
		ExtCreatePen = 95,
		AlphaBlend = 114,
	}

	/// <summary>
	/// Gets a value indicating whether a drawing could not be written as plain GDI (translucent colours, a path
	/// gradient, an image with transparency or image attributes, a nested metafile): it was written as an alpha-blended
	/// raster.
	/// </summary>
	public bool NeedsRaster { get; private set; }

	/// <summary>Gets the number of records written (the header and EMR_EOF excluded).</summary>
	public int RecordCount => this.recordCount;

	/// <summary>Gets the number of entries of the object table, the reserved index 0 included.</summary>
	public static int Handles => 3;

	/// <summary>Gets the records.</summary>
	public ReadOnlySpan<byte> Records => this.records.Span;

	/// <summary>Gets the bounds of the drawing in device pixels, or <see langword="null"/>.</summary>
	public RectangleF? Bounds => this.hasBounds ? this.bounds : null;

	/// <summary>Fills path geometry in world coordinates.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="points">The points.</param>
	/// <param name="types">The point types.</param>
	/// <param name="winding">Whether the winding rule fills.</param>
	public void Fill(Graphics g, Brush brush, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding)
	{
		if (points.Length == 0 || !this.Prepare(g))
		{
			return;
		}

		Matrix3x2 m = g.GetWorldToDevice();
		PointF[] device = Transform(points, m);
		PointF[] world = points.ToArray();
		byte[] typeArray = types.ToArray();
		this.FillShape(g, brush, () => this.WritePath(device, typeArray), winding, DeviceBounds(device), pg => pg.FillPathCore(brush, new GraphicsPath(world, typeArray, winding ? FillMode.Winding : FillMode.Alternate)));
	}

	/// <summary>Strokes path geometry in world coordinates with a pen.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="types">The point types.</param>
	public void Stroke(Graphics g, Pen pen, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types)
	{
		if (points.Length == 0 || !this.Prepare(g))
		{
			return;
		}

		PathGeometry geometry = new(points, types, FillRule.EvenOdd);
		PointF[] world = points.ToArray();
		byte[] worldTypes = types.ToArray();
		PenDescription description = new();
		pen.FillDescription(description);
		Matrix3x2 m = g.GetWorldToDevice();
		RectangleF surface = g.SurfaceBounds;
		StrokeResult stroke = Stroker.Stroke(geometry, description, m, 0.1F, new RectangleF(surface.X - 1, surface.Y - 1, surface.Width + 2, surface.Height + 2));
		if (stroke.Polygon.Contours.Count > 0)
		{
			List<PointF[]> contours = stroke.Polygon.Contours;
			RectangleF box = RectangleF.Empty;
			bool first = true;
			foreach (PointF[] c in contours)
			{
				RectangleF b = DeviceBounds(c);
				box = first ? b : RectangleF.Union(box, b);
				first = false;
			}

			this.FillShape(
				g,
				pen.StrokeBrush,
				() => this.WritePolygonPath(contours),
				stroke.Polygon.FillRule == FillRule.NonZero,
				box,
				pg => pg.DrawPathCore(pen, new GraphicsPath(world, worldTypes)),
				contours);
		}

		if (stroke.Hairlines is { FigureCount: > 0 } hairlines)
		{
			if (pen.StrokeBrush is SolidBrush { Color.A: 255 } solid)
			{
				this.CosmeticLines(solid.Color, hairlines);
			}
			else
			{
				RectangleF box = RectangleF.Empty;
				for (int i = 0; i < hairlines.FigureCount; i++)
				{
					RectangleF b = DeviceBounds(hairlines.GetFigure(i));
					box = i == 0 ? b : RectangleF.Union(box, b);
				}

				box.Inflate(1, 1);
				this.AlphaPatch(g, box, pg => pg.DrawPathCore(pen, new GraphicsPath(world, worldTypes)));
			}
		}
	}

	/// <summary>Fills a region.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="region">The region, in world coordinates.</param>
	public void FillRegion(Graphics g, Brush brush, Region region)
	{
		if (!this.Prepare(g))
		{
			return;
		}

		using Region device = region.Clone();
		device.Transform(g.GetWorldToDevice());
		RectangleF surface = g.SurfaceBounds;
		ScanRegion scans = device.GetScans(0F, Rectangle.Truncate(surface));
		List<PointF[]> rects = [];
		for (int b = 0; b < scans.BandCount; b++)
		{
			ReadOnlySpan<int> intervals = scans.Intervals(b);
			for (int i = 0; i < intervals.Length; i += 2)
			{
				rects.Add([new(intervals[i], scans.BandTop(b)), new(intervals[i + 1], scans.BandTop(b)), new(intervals[i + 1], scans.BandBottom(b)), new(intervals[i], scans.BandBottom(b))]);
			}
		}

		if (rects.Count == 0)
		{
			return;
		}

		RectangleF box = scans.GetBounds();
		this.FillShape(g, brush, () => this.WritePolygonPath(rects), true, box, pg => pg.FillRegion(brush, region), rects);
	}

	/// <summary>Writes <see cref="Graphics.Clear"/>: the surface inside the clip, in a colour.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="color">The colour.</param>
	public void Clear(Graphics g, Color color)
	{
		if (!this.Prepare(g))
		{
			return;
		}

		RectangleF surface = g.SurfaceBounds;
		PointF[] rect = [new(surface.Left, surface.Top), new(surface.Right, surface.Top), new(surface.Right, surface.Bottom), new(surface.Left, surface.Bottom)];
		Color opaque = color;
		if (color.A != 255)
		{
			if (!this.whitePage)
			{
				this.AlphaPatch(g, surface, pg => pg.Clear(color));
				return;
			}

			// On white paper the cleared pixels show as the colour over white.
			int a = color.A;
			opaque = Color.FromArgb(Over(color.R, a), Over(color.G, a), Over(color.B, a));
		}

		if (this.whitePage && opaque.ToArgb() == Color.White.ToArgb() && g.EffectiveClip.IsInfiniteNode)
		{
			// The whole page cleared to white: white paper again.
			this.drawn.Clear();
			this.SolidPolygons(opaque, [rect], true, surface);
			this.drawn.Clear();
			return;
		}

		this.SolidPolygons(opaque, [rect], true, surface);
	}

	/// <summary>Writes a string as the filled outlines of its glyphs.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="layout">The layout rectangle.</param>
	/// <param name="format">The format, or <see langword="null"/>.</param>
	public void DrawString(Graphics g, string text, Font font, Brush brush, RectangleF layout, StringFormat? format)
	{
		if (!this.Prepare(g))
		{
			return;
		}

		Polylines figures = new();
		g.BuildTextFigures(text, font, layout, format, figures);
		if (figures.FigureCount == 0)
		{
			return;
		}

		Matrix3x2 m = g.GetWorldToDevice();
		List<PointF[]> contours = new(figures.FigureCount);
		RectangleF box = RectangleF.Empty;
		for (int i = 0; i < figures.FigureCount; i++)
		{
			PointF[] c = Transform(figures.GetFigure(i), m);
			if (c.Length < 3)
			{
				continue;
			}

			RectangleF b = DeviceBounds(c);
			box = contours.Count == 0 ? b : RectangleF.Union(box, b);
			contours.Add(c);
		}

		if (contours.Count > 0)
		{
			this.FillShape(g, brush, () => this.WritePolygonPath(contours), true, box, pg => pg.DrawString(text, font, brush, layout, format), contours);
		}
	}

	/// <summary>Writes an image drawn into a parallelogram.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="upperLeft">The destination of the upper-left corner of the source.</param>
	/// <param name="upperRight">The destination of the upper-right corner.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner.</param>
	/// <param name="srcRect">The source rectangle, in pixels.</param>
	/// <param name="attributes">The image attributes, or <see langword="null"/>.</param>
	public void DrawImage(Graphics g, Image image, PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, ImageAttributes? attributes)
	{
		if (!this.Prepare(g))
		{
			return;
		}

		Matrix3x2 m = g.GetWorldToDevice();
		PointF ul = Transform(upperLeft, m), ur = Transform(upperRight, m), ll = Transform(lowerLeft, m);
		PointF lr = new(ur.X + ll.X - ul.X, ur.Y + ll.Y - ul.Y);
		PointF[] quad = [ul, ur, lr, ll];
		RectangleF box = DeviceBounds(quad);
		box.Intersect(g.SurfaceBounds);
		if (box.Width <= 0 || box.Height <= 0)
		{
			return;
		}

		bool upright = MathF.Abs(ur.Y - ul.Y) < 0.01F && MathF.Abs(ll.X - ul.X) < 0.01F;

		// An image whose only transparency is its alpha channel, drawn on a part of a printed page where nothing was
		// drawn yet: on white paper it is exactly its pixels over white, an opaque image.
		bool overWhite = this.whitePage && attributes is null && image is Bitmap && this.IsBlank(box);
		if (attributes is null && upright && image is Bitmap bitmap && TryOpaqueDib(bitmap, srcRect, MathF.Abs(ur.X - ul.X), MathF.Abs(ll.Y - ul.Y), overWhite, out byte[]? dib, out int width, out int height))
		{
			// Nearest neighbour keeps the pixels (COLORONCOLOR); the other modes are smoothed (HALFTONE).
			this.SetStretchMode(g.InterpolationMode == InterpolationMode.NearestNeighbor ? 3 : 4);
			this.StretchDib(dib, width, height, ul.X, ul.Y, ur.X - ul.X, ll.Y - ul.Y, box);
			return;
		}

		void Draw(Graphics pg) => pg.DrawImage(image, [upperLeft, upperRight, lowerLeft], srcRect, GraphicsUnit.Pixel, attributes);
		if (attributes is null && image is Bitmap opaque && (overWhite || IsOpaque(opaque, srcRect)))
		{
			// An opaque image (or one over white paper) that is rotated or skewed: its raster on white, clipped to the
			// parallelogram.
			this.OpaquePatch(g, box, Draw, () => this.WritePolygonPath([quad]));
			return;
		}

		this.AlphaPatch(g, box, Draw);
	}

	/// <summary>Writes a drawing that has no GDI equivalent (a nested metafile, for example) as its raster.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="deviceBounds">The bounds of the drawing, in device pixels.</param>
	/// <param name="draw">Draws it on a graphics with the state of <paramref name="g"/>.</param>
	public void Raster(Graphics g, RectangleF deviceBounds, Action<Graphics> draw)
	{
		if (this.Prepare(g))
		{
			this.AlphaPatch(g, deviceBounds, draw);
		}
	}

	/// <summary>Assembles a plain EMF file: EMR_HEADER, the records and EMR_EOF.</summary>
	/// <param name="frame">The picture frame in reference device pixels, or an empty rectangle for the bounds.</param>
	/// <param name="description">The description, or <see langword="null"/>.</param>
	/// <returns>The bytes.</returns>
	public byte[] Finish(RectangleF frame, string? description)
	{
		EmfPlusBuffer file = new(this.records.Length + 256);
		Rectangle deviceBounds = this.hasBounds
			? Rectangle.FromLTRB((int)MathF.Floor(this.bounds.Left), (int)MathF.Floor(this.bounds.Top), (int)MathF.Ceiling(this.bounds.Right), (int)MathF.Ceiling(this.bounds.Bottom))
			: Rectangle.Empty;
		if (frame.Width <= 0 || frame.Height <= 0)
		{
			frame = deviceBounds;
		}

		MetafileRecorder.WriteEmfHeader(file, this.device, this.hasBounds ? deviceBounds : null, frame, description, Handles);
		file.Bytes(this.records.Span);
		MetafileRecorder.WriteEmfEof(file);
		file.PatchU32(48, (uint)file.Length);
		file.PatchU32(52, (uint)(this.recordCount + 2));
		return file.ToArray();
	}

	private static int Over(int channel, int alpha) => ((channel * alpha) + (255 * (255 - alpha)) + 127) / 255;

	private static PointF Transform(PointF p, in Matrix3x2 m)
	{
		Vector2 v = Vector2.Transform(new Vector2(p.X, p.Y), m);
		return new PointF(v.X, v.Y);
	}

	private static PointF[] Transform(ReadOnlySpan<PointF> points, in Matrix3x2 m)
	{
		PointF[] result = new PointF[points.Length];
		for (int i = 0; i < points.Length; i++)
		{
			result[i] = Transform(points[i], m);
		}

		return result;
	}

	private static RectangleF DeviceBounds(ReadOnlySpan<PointF> points)
	{
		float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
		foreach (PointF p in points)
		{
			if (MathCompat.IsFinite(p.X) && MathCompat.IsFinite(p.Y))
			{
				minX = MathF.Min(minX, p.X);
				minY = MathF.Min(minY, p.Y);
				maxX = MathF.Max(maxX, p.X);
				maxY = MathF.Max(maxY, p.Y);
			}
		}

		return minX > maxX ? RectangleF.Empty : RectangleF.FromLTRB(minX, minY, maxX, maxY);
	}

	/// <summary>Returns whether every colour a brush paints is opaque.</summary>
	private static bool IsOpaque(Brush brush) => brush switch
	{
		SolidBrush s => s.Color.A == 255,
		HatchBrush h => h.ForegroundColor.A == 255 && h.BackgroundColor.A == 255,
		LinearGradientBrush l => l.LinearColors.All(c => c.A == 255)
			&& (l.InterpolationColors is not { Colors.Length: > 1 } blend || blend.Colors.All(c => c.A == 255)),
		TextureBrush t => t.WrapMode != WrapMode.Clamp && t.Image is Bitmap b && IsOpaque(b, new RectangleF(0, 0, b.Width, b.Height)),
		_ => false,
	};

	private static bool IsOpaque(Bitmap bitmap, RectangleF srcRect)
	{
		if (!Image.IsAlphaPixelFormat(bitmap.PixelFormat) && (bitmap.PixelFormat & PixelFormat.Indexed) == 0)
		{
			return true;
		}

		Rectangle r = Rectangle.Intersect(
			Rectangle.FromLTRB((int)MathF.Floor(MathF.Min(srcRect.Left, srcRect.Right)), (int)MathF.Floor(MathF.Min(srcRect.Top, srcRect.Bottom)), (int)MathF.Ceiling(MathF.Max(srcRect.Left, srcRect.Right)), (int)MathF.Ceiling(MathF.Max(srcRect.Top, srcRect.Bottom))),
			new Rectangle(0, 0, bitmap.Width, bitmap.Height));
		if (r.Width <= 0 || r.Height <= 0)
		{
			return false;
		}

		BitmapData data = bitmap.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			int[] row = new int[r.Width];
			for (int y = 0; y < r.Height; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, r.Width);
				foreach (int p in row)
				{
					if ((uint)p >> 24 != 255)
					{
						return false;
					}
				}
			}

			return true;
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	/// <summary>
	/// Returns the source rectangle of an opaque bitmap (or of any bitmap with <paramref name="overWhite"/>: its pixels
	/// over white) as a bottom-up 24-bit DIB (BITMAPINFOHEADER and bits), resampled to the destination when it is more
	/// than twice as large.
	/// </summary>
	private static bool TryOpaqueDib(Bitmap bitmap, RectangleF srcRect, float destWidth, float destHeight, bool overWhite, out byte[] dib, out int width, out int height)
	{
		dib = [];
		width = height = 0;
		if (srcRect.Width <= 0 || srcRect.Height <= 0 || srcRect.X != MathF.Floor(srcRect.X) || srcRect.Y != MathF.Floor(srcRect.Y)
			|| srcRect.Width != MathF.Floor(srcRect.Width) || srcRect.Height != MathF.Floor(srcRect.Height)
			|| srcRect.Right > bitmap.Width || srcRect.Bottom > bitmap.Height || srcRect.X < 0 || srcRect.Y < 0 || !(overWhite || IsOpaque(bitmap, srcRect)))
		{
			return false;
		}

		Rectangle source = Rectangle.Truncate(srcRect);
		Bitmap pixels = bitmap;
		Bitmap? resampled = null;
		try
		{
			double dest = Math.Max(1, (double)destWidth) * Math.Max(1, (double)destHeight);
			if ((double)source.Width * source.Height > 2 * dest)
			{
				// Far more pixels than the device draws: resampled to the destination.
				int w = Math.Max(1, (int)MathF.Ceiling(destWidth)), h = Math.Max(1, (int)MathF.Ceiling(destHeight));
				resampled = new Bitmap(w, h, PixelFormat.Format32bppArgb);
				using (Graphics rg = Graphics.FromImage(resampled))
				{
					rg.InterpolationMode = InterpolationMode.HighQualityBicubic;
					rg.PixelOffsetMode = PixelOffsetMode.Half;
					using ImageAttributes tile = new();
					tile.SetWrapMode(WrapMode.TileFlipXY);
					rg.DrawImage(bitmap, new Rectangle(0, 0, w, h), source.X, source.Y, source.Width, source.Height, GraphicsUnit.Pixel, tile);
				}

				pixels = resampled;
				source = new Rectangle(0, 0, w, h);
			}

			dib = Dib24(pixels, source);
			width = source.Width;
			height = source.Height;
			return true;
		}
		finally
		{
			resampled?.Dispose();
		}
	}

	/// <summary>Returns a bottom-up 24-bit DIB of a rectangle of a bitmap, its pixels over white.</summary>
	private static byte[] Dib24(Bitmap bitmap, Rectangle rect)
	{
		int stride = ((rect.Width * 3) + 3) & ~3;
		byte[] dib = new byte[40 + (stride * rect.Height)];
		WriteInfoHeader(dib, rect.Width, rect.Height, 24, stride * rect.Height);
		BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte[] row = new byte[rect.Width * 4];
			for (int y = 0; y < rect.Height; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
				int o = 40 + ((rect.Height - 1 - y) * stride);
				for (int x = 0; x < rect.Width; x++)
				{
					int a = row[(x * 4) + 3];
					dib[o++] = (byte)Over(row[x * 4], a);
					dib[o++] = (byte)Over(row[(x * 4) + 1], a);
					dib[o++] = (byte)Over(row[(x * 4) + 2], a);
				}
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		return dib;
	}

	/// <summary>Returns a bottom-up 32-bit premultiplied DIB of a bitmap (AC_SRC_ALPHA).</summary>
	private static byte[] Dib32Premultiplied(Bitmap bitmap)
	{
		int width = bitmap.Width, height = bitmap.Height;
		byte[] dib = new byte[40 + (width * 4 * height)];
		WriteInfoHeader(dib, width, height, 32, width * 4 * height);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
		try
		{
			for (int y = 0; y < height; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), dib, 40 + ((height - 1 - y) * width * 4), width * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		return dib;
	}

	private static void WriteInfoHeader(byte[] dib, int width, int height, int bits, int imageSize)
	{
		Span<byte> h = dib.AsSpan(0, 40);
		h.Clear();
		Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(h, 40);
		Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(h[4..], width);
		Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(h[8..], height);
		Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(h[12..], 1);
		Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(h[14..], (ushort)bits);
		Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(h[20..], imageSize);
	}

	/// <summary>
	/// Writes a fill of a shape with a brush: solid and hatch brushes as GDI brushes, other opaque brushes as the raster
	/// of the brush clipped to the shape, translucent brushes as an alpha-blended raster of the drawing.
	/// </summary>
	private void FillShape(Graphics g, Brush brush, Action writePath, bool winding, RectangleF box, Action<Graphics> draw, List<PointF[]>? polygons = null)
	{
		box.Intersect(g.SurfaceBounds);
		if (box.Width <= 0 || box.Height <= 0)
		{
			return;
		}

		if (!IsOpaque(brush))
		{
			box.Inflate(1, 1);
			this.AlphaPatch(g, box, draw);
			return;
		}

		if (brush is SolidBrush solid && polygons is not null)
		{
			this.SolidPolygons(solid.Color, polygons, winding, box);
			return;
		}

		if (brush is SolidBrush or HatchBrush)
		{
			this.SelectBrush(brush);
			this.Select(NullPen);
			this.SetFillMode(winding);
			this.Empty(EmfRecordKind.BeginPath);
			writePath();
			this.Empty(EmfRecordKind.EndPath);
			this.BoundsRecord(EmfRecordKind.FillPath, box);
			this.AddBounds(box);
			return;
		}

		// A gradient or a tiled texture: the brush over the bounds, clipped to the shape. A gradient is smooth: its
		// raster is at most 150 dpi.
		using Region all = new();
		this.SetStretchMode(4);
		this.OpaquePatch(
			g,
			box,
			pg => pg.FillRegion(brush, all),
			() =>
			{
				this.SetFillMode(winding);
				writePath();
			},
			brush is LinearGradientBrush ? 150F : float.PositiveInfinity);
	}

	private void SolidPolygons(Color color, List<PointF[]> polygons, bool winding, RectangleF box)
	{
		this.SelectSolidBrush(color);
		this.Select(NullPen);
		this.SetFillMode(winding);
		this.PolyPolygon(polygons, box);
		this.AddBounds(box);
	}

	private void CosmeticLines(Color color, Polylines lines)
	{
		// A cosmetic pen is one device pixel wide whatever the mapping, as GDI+ draws hairlines.
		this.DeleteSlot(PenSlot);
		int at = this.Begin(EmfRecordKind.ExtCreatePen);
		this.records.U32(PenSlot);
		this.records.U32(0); // offBmi
		this.records.U32(0); // cbBmi
		this.records.U32(0); // offBits
		this.records.U32(0); // cbBits
		this.records.U32(0); // PS_COSMETIC | PS_SOLID
		this.records.U32(1); // width
		this.records.U32(0); // BS_SOLID
		this.ColorRef(color);
		this.records.U32(0); // hatch
		this.records.U32(0); // no style entries
		this.End(at);
		this.Select(PenSlot);
		for (int i = 0; i < lines.FigureCount; i++)
		{
			ReadOnlySpan<PointF> figure = lines.GetFigure(i);
			if (figure.Length < 2)
			{
				continue;
			}

			RectangleF box = DeviceBounds(figure);
			this.Empty(EmfRecordKind.BeginPath);
			this.MoveTo(figure[0]);
			this.PolyTo(EmfRecordKind.PolylineTo, EmfRecordKind.PolylineTo16, figure[1..], box);
			if (lines.IsClosed(i))
			{
				this.Empty(EmfRecordKind.CloseFigure);
			}

			this.Empty(EmfRecordKind.EndPath);
			box.Inflate(1, 1);
			this.BoundsRecord(EmfRecordKind.StrokePath, box);
			this.AddBounds(box);
		}
	}

	/// <summary>
	/// Draws on a white raster of a device rectangle and writes it under a clip to a path (the shape of an opaque
	/// drawing).
	/// </summary>
	private void OpaquePatch(Graphics g, RectangleF box, Action<Graphics> draw, Action writeClipPath, float maxDpi = float.PositiveInfinity)
	{
		using Bitmap? patch = this.RenderPatch(g, box, draw, out Rectangle rect, white: true, useClip: false, maxDpi);
		if (patch is null)
		{
			return;
		}

		this.Empty(EmfRecordKind.SaveDC);
		this.Empty(EmfRecordKind.BeginPath);
		writeClipPath();
		this.Empty(EmfRecordKind.EndPath);
		this.U32Record(EmfRecordKind.SelectClipPath, RgnAnd);
		this.StretchDib(Dib24(patch, new Rectangle(0, 0, patch.Width, patch.Height)), patch.Width, patch.Height, rect.X, rect.Y, rect.Width, rect.Height, rect);
		this.I32Record(EmfRecordKind.RestoreDC, -1);
	}

	/// <summary>Draws on a transparent raster of a device rectangle and writes it alpha-blended.</summary>
	private void AlphaPatch(Graphics g, RectangleF box, Action<Graphics> draw)
	{
		this.NeedsRaster = true;
		using Bitmap? patch = this.RenderPatch(g, box, draw, out Rectangle rect, white: false, useClip: true, float.PositiveInfinity);
		if (patch is null)
		{
			return;
		}

		byte[] dib = Dib32Premultiplied(patch);
		int at = this.Begin(EmfRecordKind.AlphaBlend);
		this.RectL(rect);
		this.records.I32(rect.X * Scale);
		this.records.I32(rect.Y * Scale);
		this.records.I32(rect.Width * Scale);
		this.records.I32(rect.Height * Scale);
		this.records.U32(0x01FF0000); // AC_SRC_OVER, 0, SourceConstantAlpha 255, AC_SRC_ALPHA
		this.records.I32(0); // xSrc
		this.records.I32(0); // ySrc
		this.records.F32(1);
		this.records.F32(0);
		this.records.F32(0);
		this.records.F32(1);
		this.records.F32(0);
		this.records.F32(0);
		this.records.U32(0); // BkColorSrc
		this.records.U32(0); // DIB_RGB_COLORS
		this.records.U32(108); // offBmiSrc
		this.records.U32(40);
		this.records.U32(148); // offBitsSrc
		this.records.U32((uint)(dib.Length - 40));
		this.records.I32(patch.Width);
		this.records.I32(patch.Height);
		this.records.Bytes(dib);
		this.End(at);
		this.AddBounds(rect);
	}

	/// <summary>
	/// Draws on a raster of a device rectangle, with the state of the recording graphics (transformations, page unit,
	/// rendering settings and, with <paramref name="useClip"/>, the clip), at most 4 megapixels (scaled down beyond).
	/// </summary>
	private Bitmap? RenderPatch(Graphics g, RectangleF box, Action<Graphics> draw, out Rectangle rect, bool white, bool useClip, float maxDpi)
	{
		box.Intersect(g.SurfaceBounds);
		rect = Rectangle.FromLTRB((int)MathF.Floor(box.Left), (int)MathF.Floor(box.Top), (int)MathF.Ceiling(box.Right), (int)MathF.Ceiling(box.Bottom));
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return null;
		}

		float s = (long)rect.Width * rect.Height > MaxPatchPixels ? MathF.Sqrt(MaxPatchPixels / ((float)rect.Width * rect.Height)) : 1F;
		s = MathF.Min(s, maxDpi / MathF.Max(g.DpiX, g.DpiY));
		int w = Math.Max(1, (int)MathF.Ceiling(rect.Width * s)), h = Math.Max(1, (int)MathF.Ceiling(rect.Height * s));
		Bitmap patch = new(w, h, PixelFormat.Format32bppArgb);
		try
		{
			patch.SetResolution(g.DpiX, g.DpiY);
			using Graphics pg = Graphics.FromImage(patch);
			if (white)
			{
				pg.Clear(Color.White);
			}

			pg.PrepareRasterOf(g, rect.Location, s, useClip);
			draw(pg);
			return patch;
		}
		catch
		{
			patch.Dispose();
			throw;
		}
	}

	/// <summary>Writes the clip of the graphics when it changed; returns <see langword="false"/> when nothing is visible.</summary>
	private bool Prepare(Graphics g)
	{
		Region clip = g.EffectiveClip;
		if (clip.IsInfiniteNode)
		{
			if (this.clipSet)
			{
				this.ClipRegion(null, RectangleF.Empty);
			}

			return true;
		}

		RectangleF surface = g.SurfaceBounds;
		ScanRegion scans = clip.GetScans(0.5F, Rectangle.Truncate(surface));
		if (scans.IsEmpty)
		{
			return false;
		}

		// RGNDATA: the rectangles of the bands.
		int count = 0;
		for (int b = 0; b < scans.BandCount; b++)
		{
			count += scans.Intervals(b).Length / 2;
		}

		Rectangle bounds = scans.GetBounds();
		byte[] data = new byte[32 + (count * 16)];
		Span<byte> d = data;
		Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d, 32);
		Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[4..], 1); // RDH_RECTANGLES
		Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[8..], count);
		Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(d[12..], count * 16);
		WriteRect(d[16..], bounds);
		int o = 32;
		for (int b = 0; b < scans.BandCount; b++)
		{
			ReadOnlySpan<int> intervals = scans.Intervals(b);
			for (int i = 0; i < intervals.Length; i += 2)
			{
				WriteRect(d[o..], Rectangle.FromLTRB(intervals[i], scans.BandTop(b), intervals[i + 1], scans.BandBottom(b)));
				o += 16;
			}
		}

		if (!this.clipSet || this.clipData is null || !data.AsSpan().SequenceEqual(this.clipData))
		{
			this.ClipRegion(data, bounds);
		}

		return true;

		static void WriteRect(Span<byte> s, Rectangle r)
		{
			Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(s, r.Left);
			Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(s[4..], r.Top);
			Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(s[8..], r.Right);
			Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(s[12..], r.Bottom);
		}
	}

	private void ClipRegion(byte[]? data, RectangleF bounds)
	{
		_ = bounds;
		int at = this.Begin(EmfRecordKind.ExtSelectClipRgn);
		this.records.U32((uint)(data?.Length ?? 0));
		this.records.U32(RgnCopy);
		if (data is not null)
		{
			this.records.Bytes(data);
		}

		this.End(at);
		this.clipData = data;
		this.clipSet = data is not null;
	}

	private void SetFillMode(bool winding) => this.U32Record(EmfRecordKind.SetPolyFillMode, winding ? 2u : 1u);

	private void SetStretchMode(int mode)
	{
		if (mode != this.stretchMode)
		{
			this.U32Record(EmfRecordKind.SetStretchBltMode, (uint)mode);
			this.stretchMode = mode;
		}
	}

	private void SelectSolidBrush(Color color)
	{
		this.DeleteSlot(BrushSlot);
		int at = this.Begin(EmfRecordKind.CreateBrushIndirect);
		this.records.U32(BrushSlot);
		this.records.U32(0); // BS_SOLID
		this.ColorRef(color);
		this.records.U32(0);
		this.End(at);
		this.Select(BrushSlot);
	}

	private void SelectBrush(Brush brush)
	{
		if (brush is SolidBrush solid)
		{
			this.SelectSolidBrush(solid.Color);
			return;
		}

		// A hatch brush: its 8 x 8 pattern in device pixels, as GDI+ draws it (the pattern drawn by SDM).
		HatchBrush hatch = (HatchBrush)brush;
		using Bitmap pattern = new(8, 8, PixelFormat.Format32bppArgb);
		using (Graphics pg = Graphics.FromImage(pattern))
		{
			pg.FillRectangle(hatch, 0, 0, 8, 8);
		}

		byte[] dib = Dib24(pattern, new Rectangle(0, 0, 8, 8));
		this.DeleteSlot(BrushSlot);
		int at = this.Begin(EmfRecordKind.CreateDIBPatternBrushPt);
		this.records.U32(BrushSlot);
		this.records.U32(0); // DIB_RGB_COLORS
		this.records.U32(32); // offBmi
		this.records.U32(40);
		this.records.U32(72); // offBits
		this.records.U32((uint)(dib.Length - 40));
		this.records.Bytes(dib);
		this.End(at);
		this.Select(BrushSlot);
	}

	private void DeleteSlot(int slot)
	{
		// The slot is reused: select a stock object, then delete the previous object.
		int bit = 1 << slot;
		if ((this.createdSlots & bit) != 0)
		{
			this.Select(slot == BrushSlot ? WhiteBrush : NullPen);
			this.U32Record(EmfRecordKind.DeleteObject, (uint)slot);
		}

		this.createdSlots |= bit;
	}

	private void Select(uint handle) => this.U32Record(EmfRecordKind.SelectObject, handle);

	private void Select(int slot) => this.Select((uint)slot);

	private void PolyPolygon(List<PointF[]> polygons, RectangleF box)
	{
		int total = polygons.Sum(p => p.Length);
		bool small = Fits16(polygons);
		int at = this.Begin(small ? EmfRecordKind.PolyPolygon16 : EmfRecordKind.PolyPolygon);
		this.RectL(box);
		this.records.U32((uint)polygons.Count);
		this.records.U32((uint)total);
		foreach (PointF[] p in polygons)
		{
			this.records.U32((uint)p.Length);
		}

		foreach (PointF[] p in polygons)
		{
			foreach (PointF q in p)
			{
				this.Point(q, small);
			}
		}

		this.End(at);
	}

	private void WritePolygonPath(List<PointF[]> polygons)
	{
		foreach (PointF[] p in polygons)
		{
			if (p.Length == 0)
			{
				continue;
			}

			this.MoveTo(p[0]);
			if (p.Length > 1)
			{
				this.PolyTo(EmfRecordKind.PolylineTo, EmfRecordKind.PolylineTo16, p.AsSpan(1), DeviceBounds(p));
			}

			this.Empty(EmfRecordKind.CloseFigure);
		}
	}

	/// <summary>Writes path geometry in device pixels: figures of lines and cubic Béziers.</summary>
	private void WritePath(PointF[] points, byte[] types)
	{
		int i = 0;
		while (i < points.Length)
		{
			int start = i;
			this.MoveTo(points[i]);
			i++;
			bool closed = (types[start] & (byte)PathPointFlags.CloseSubpath) != 0;
			while (i < points.Length && (types[i] & (byte)PathPointFlags.TypeMask) != (byte)PathPointFlags.Start)
			{
				int kind = types[i] & (byte)PathPointFlags.TypeMask;
				int run = i;
				while (run < points.Length && (types[run] & (byte)PathPointFlags.TypeMask) == kind)
				{
					run++;
					if ((types[run - 1] & (byte)PathPointFlags.CloseSubpath) != 0)
					{
						closed = true;
						break;
					}
				}

				if (kind == (byte)PathPointFlags.Bezier)
				{
					int n = (run - i) / 3 * 3;
					if (n > 0)
					{
						this.PolyTo(EmfRecordKind.PolyBezierTo, EmfRecordKind.PolyBezierTo16, points.AsSpan(i, n), DeviceBounds(points.AsSpan(i, n)));
					}

					if (n < run - i)
					{
						this.PolyTo(EmfRecordKind.PolylineTo, EmfRecordKind.PolylineTo16, points.AsSpan(i + n, run - i - n), DeviceBounds(points.AsSpan(i + n, run - i - n)));
					}
				}
				else
				{
					this.PolyTo(EmfRecordKind.PolylineTo, EmfRecordKind.PolylineTo16, points.AsSpan(i, run - i), DeviceBounds(points.AsSpan(i, run - i)));
				}

				i = run;
				if (closed)
				{
					break;
				}
			}

			if (closed)
			{
				this.Empty(EmfRecordKind.CloseFigure);
			}
		}
	}

	private void MoveTo(PointF p)
	{
		int at = this.Begin(EmfRecordKind.MoveToEx);
		this.Point(p, false);
		this.End(at);
	}

	private void PolyTo(EmfRecordKind kind32, EmfRecordKind kind16, ReadOnlySpan<PointF> points, RectangleF box)
	{
		bool small = Fits16(points);
		int at = this.Begin(small ? kind16 : kind32);
		this.RectL(box);
		this.records.U32((uint)points.Length);
		foreach (PointF p in points)
		{
			this.Point(p, small);
		}

		this.End(at);
	}

	private void StretchDib(byte[] dib, int width, int height, float x, float y, float cx, float cy, RectangleF box)
	{
		int at = this.Begin(EmfRecordKind.StretchDIBits);
		this.RectL(box);
		this.records.I32(Logical(x));
		this.records.I32(Logical(y));
		this.records.I32(0); // xSrc
		this.records.I32(0); // ySrc
		this.records.I32(width);
		this.records.I32(height);
		this.records.U32(80); // offBmiSrc
		this.records.U32(40);
		this.records.U32(120); // offBitsSrc
		this.records.U32((uint)(dib.Length - 40));
		this.records.U32(0); // DIB_RGB_COLORS
		this.records.U32(SrcCopy);
		this.records.I32(Logical(x + cx) - Logical(x));
		this.records.I32(Logical(y + cy) - Logical(y));
		this.records.Bytes(dib);
		this.End(at);
		this.AddBounds(box);
	}

	private static bool Fits16(ReadOnlySpan<PointF> points)
	{
		foreach (PointF p in points)
		{
			if (!(MathF.Abs(p.X * Scale) < 32000F && MathF.Abs(p.Y * Scale) < 32000F))
			{
				return false;
			}
		}

		return true;
	}

	private static bool Fits16(List<PointF[]> polygons)
	{
		foreach (PointF[] p in polygons)
		{
			if (!Fits16(p))
			{
				return false;
			}
		}

		return true;
	}

	private static int Logical(float v) => MathCompat.IsFinite(v) ? (int)MathCompat.Clamp(MathF.Round(v * Scale), -(1 << 30), 1 << 30) : 0;

	private void Point(PointF p, bool small)
	{
		if (small)
		{
			this.records.I16((short)Logical(p.X));
			this.records.I16((short)Logical(p.Y));
		}
		else
		{
			this.records.I32(Logical(p.X));
			this.records.I32(Logical(p.Y));
		}
	}

	private void ColorRef(Color c)
	{
		this.records.U8(c.R);
		this.records.U8(c.G);
		this.records.U8(c.B);
		this.records.U8(0);
	}

	private void RectL(RectangleF box)
	{
		// Device units, inclusive.
		this.records.I32((int)MathF.Floor(Clamp(box.Left)));
		this.records.I32((int)MathF.Floor(Clamp(box.Top)));
		this.records.I32((int)MathF.Ceiling(Clamp(box.Right)));
		this.records.I32((int)MathF.Ceiling(Clamp(box.Bottom)));

		static float Clamp(float v) => MathCompat.IsFinite(v) ? MathCompat.Clamp(v, -(1 << 28), 1 << 28) : 0;
	}

	private void AddBounds(RectangleF box)
	{
		if (box.Width < 0 || box.Height < 0 || !MathCompat.IsFinite(box.X + box.Y + box.Width + box.Height))
		{
			return;
		}

		this.bounds = this.hasBounds ? RectangleF.Union(this.bounds, box) : box;
		this.hasBounds = true;
		this.drawn.Add(box);
	}

	/// <summary>
	/// Returns whether nothing was drawn under a device rectangle yet (the bounds of every drawing so far are kept), so
	/// that it is still white paper there.
	/// </summary>
	private bool IsBlank(RectangleF box)
	{
		foreach (RectangleF r in this.drawn)
		{
			if (r.IntersectsWith(box))
			{
				return false;
			}
		}

		return true;
	}

	private void BoundsRecord(EmfRecordKind kind, RectangleF box)
	{
		int at = this.Begin(kind);
		this.RectL(box);
		this.End(at);
	}

	private void U32Record(EmfRecordKind kind, uint value)
	{
		int at = this.Begin(kind);
		this.records.U32(value);
		this.End(at);
	}

	private void I32Record(EmfRecordKind kind, int value)
	{
		int at = this.Begin(kind);
		this.records.I32(value);
		this.End(at);
	}

	private void SizeRecord(EmfRecordKind kind, int cx, int cy)
	{
		int at = this.Begin(kind);
		this.records.I32(cx);
		this.records.I32(cy);
		this.End(at);
	}

	private void Empty(EmfRecordKind kind) => this.End(this.Begin(kind));

	private int Begin(EmfRecordKind kind)
	{
		int at = this.records.Length;
		this.records.U32((uint)kind);
		this.records.U32(0);
		return at;
	}

	private void End(int at)
	{
		this.records.Align4();
		this.records.PatchU32(at + 4, (uint)(this.records.Length - at));
		this.recordCount++;
	}
}
