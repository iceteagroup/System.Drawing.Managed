// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <content>
/// Lines, shapes, pens and brushes ([MS-WMF] 2.3.3 drawing records, 2.2.1.1 Brush, 2.2.1.4 Pen).
/// </content>
internal sealed partial class WmfPlayback
{
	// GDI cosmetic pen styles, in device pixels: PS_DASH, PS_DOT, PS_DASHDOT, PS_DASHDOTDOT, PS_ALTERNATE.
	private static readonly float[] DashPattern = { 18, 6 };
	private static readonly float[] DotPattern = { 3, 3 };
	private static readonly float[] DashDotPattern = { 9, 6, 3, 6 };
	private static readonly float[] DashDotDotPattern = { 9, 3, 3, 3, 3, 3 };
	private static readonly float[] AlternatePattern = { 1, 1 };

	/// <summary>Resolves a COLORREF ([MS-WMF] 2.2.2.8), including palette-relative values, to an opaque colour.</summary>
	/// <param name="colorRef">The COLORREF.</param>
	/// <returns>The colour.</returns>
	private Color Resolve(uint colorRef)
	{
		if ((colorRef >> 24) == 1)
		{
			// PALETTEINDEX: an index into the selected logical palette.
			return Color.FromArgb((int)WmfDib.PaletteColor(this.dc.Palette, (int)(colorRef & 0xFFFF)));
		}

		return Color.FromArgb(255, (int)(colorRef & 0xFF), (int)((colorRef >> 8) & 0xFF), (int)((colorRef >> 16) & 0xFF));
	}

	private WmfRecordStatus LineTo(Vector2 to)
	{
		using GraphicsPath path = new();
		path.AddLine(this.dc.Position.X, this.dc.Position.Y, to.X, to.Y);
		this.dc.Position = to;
		this.Paint(path, fill: false, stroke: true);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus Rectangle(RectangleF rect)
	{
		rect = this.InsideFrame(rect);
		using GraphicsPath path = new();
		path.AddRectangle(rect);
		this.Paint(path, fill: true, stroke: true);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus Ellipse(RectangleF rect)
	{
		rect = this.InsideFrame(rect);
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath path = new();
		path.AddEllipse(rect);
		this.Paint(path, fill: true, stroke: true);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus RoundRect(RectangleF rect, float cornerWidth, float cornerHeight)
	{
		rect = this.InsideFrame(rect);
		float w = MathF.Min(MathF.Abs(cornerWidth), rect.Width), h = MathF.Min(MathF.Abs(cornerHeight), rect.Height);
		using GraphicsPath path = new();
		if (w <= 0 || h <= 0)
		{
			path.AddRectangle(rect);
		}
		else
		{
			path.AddArc(rect.X, rect.Y, w, h, 180, 90);
			path.AddArc(rect.Right - w, rect.Y, w, h, 270, 90);
			path.AddArc(rect.Right - w, rect.Bottom - h, w, h, 0, 90);
			path.AddArc(rect.X, rect.Bottom - h, w, h, 90, 90);
			path.CloseFigure();
		}

		this.Paint(path, fill: true, stroke: true);
		return WmfRecordStatus.Played;
	}

	/// <summary>
	/// ARC, CHORD and PIE: a bounding box and two radial points. In the GDI compatible graphics mode the arc runs
	/// counterclockwise as seen on the device (here: the frame), from the start radial to the end radial.
	/// </summary>
	private WmfRecordStatus ArcLike(WmfRecordType type, RectangleF rect, Vector2 start, Vector2 end)
	{
		rect = this.InsideFrame(rect);
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return WmfRecordStatus.Played;
		}

		float cx = rect.X + (rect.Width / 2), cy = rect.Y + (rect.Height / 2);

		// The angles of the radials on the unit circle the ellipse is a scaled copy of: a line through the centre
		// keeps meeting the ellipse at the same parameter under that scaling.
		float a0 = MathF.Atan2((start.Y - cy) / rect.Height, (start.X - cx) / rect.Width) * 180 / MathF.PI;
		float a1 = MathF.Atan2((end.Y - cy) / rect.Height, (end.X - cx) / rect.Width) * 180 / MathF.PI;

		// Counterclockwise on a y-down device is a negative GDI+ sweep in y-down logical space, and a positive one when
		// the mapping flips the y axis (y-up windows and the metric mapping modes).
		bool flipped = this.LogicalToFrame().GetDeterminant() < 0;
		float sweep = flipped ? Modulo(a1 - a0) : -Modulo(a0 - a1);
		if (sweep == 0)
		{
			// Coincident radials draw the complete ellipse.
			sweep = flipped ? 360 : -360;
		}

		using GraphicsPath path = new();
		path.AddArc(new RectangleF(-1, -1, 2, 2), a0, sweep);
		using (Matrix toRect = new(rect.Width / 2, 0, 0, rect.Height / 2, cx, cy))
		{
			path.Transform(toRect);
		}

		if (type == WmfRecordType.Pie)
		{
			path.AddLine(path.GetLastPoint(), new PointF(cx, cy));
			path.CloseFigure();
		}
		else if (type == WmfRecordType.Chord)
		{
			path.CloseFigure();
		}

		this.Paint(path, fill: type != WmfRecordType.Arc, stroke: true);
		return WmfRecordStatus.Played;

		static float Modulo(float angle) => ((angle % 360) + 360) % 360;
	}

	private WmfRecordStatus Poly(in WmfRecord r, bool closed)
	{
		int count = r.U16(0);
		if (count > WmfLimits.MaxPoints || r.WordCount < 1 + (count * 2))
		{
			throw new WmfFormatException("Too many points.");
		}

		if (count < 2)
		{
			return WmfRecordStatus.Played;
		}

		PointF[] points = ReadPoints(r, 1, count);
		using GraphicsPath path = new(this.CurrentFillMode);
		path.AddLines(points);
		if (closed)
		{
			path.CloseFigure();
		}

		this.Paint(path, fill: closed, stroke: true);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus PolyPolygon(in WmfRecord r)
	{
		int polygons = r.U16(0);
		if (polygons > WmfLimits.MaxPolygons || r.WordCount < 1 + polygons)
		{
			throw new WmfFormatException("Invalid polygon count.");
		}

		long total = 0;
		for (int i = 0; i < polygons; i++)
		{
			total += r.U16(1 + i);
		}

		if (total > WmfLimits.MaxPoints || r.WordCount < 1 + polygons + (total * 2))
		{
			throw new WmfFormatException("Too many points.");
		}

		using GraphicsPath path = new(this.CurrentFillMode);
		int word = 1 + polygons;
		for (int i = 0; i < polygons; i++)
		{
			int count = r.U16(1 + i);
			if (count >= 2)
			{
				path.StartFigure();
				path.AddLines(ReadPoints(r, word, count));
				path.CloseFigure();
			}

			word += count * 2;
		}

		if (path.PointCount > 0)
		{
			this.Paint(path, fill: true, stroke: true);
		}

		return WmfRecordStatus.Played;
	}

	private static PointF[] ReadPoints(in WmfRecord r, int firstWord, int count)
	{
		PointF[] points = new PointF[count];
		for (int i = 0; i < count; i++)
		{
			points[i] = new PointF(r.I16(firstWord + (i * 2)), r.I16(firstWord + (i * 2) + 1));
		}

		return points;
	}

	private WmfRecordStatus SetPixel(Vector2 point, uint colorRef)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Played;
		}

		// One device pixel in GDI. When a logical unit covers more than a pixel (an enlarged picture), the whole unit
		// is filled so pictures drawn pixel by pixel stay solid.
		using SolidBrush brush = new(this.Resolve(colorRef));
		Vector2 scale = this.DeviceScale;
		if (scale.X >= 1 && scale.Y >= 1)
		{
			this.graphics.FillRectangle(brush, point.X, point.Y, 1, 1);
			return WmfRecordStatus.Played;
		}

		Vector2 device = Vector2.Transform(point, this.logicalToDevice);
		this.graphics.ResetTransform();
		this.graphics.FillRectangle(brush, MathF.Floor(device.X), MathF.Floor(device.Y), 1, 1);
		this.graphics.TransformElementsCore = this.logicalToDevice;
		return WmfRecordStatus.Played;
	}

	/// <summary>Shrinks a bounding box so a PS_INSIDEFRAME pen fits inside it.</summary>
	private RectangleF InsideFrame(RectangleF rect)
	{
		WmfPen pen = this.dc.Pen;
		if (pen.LineStyle != 6 || pen.Width <= 1)
		{
			return rect;
		}

		float inset = pen.Width / 2f;
		rect.Inflate(-MathF.Min(inset, rect.Width / 2), -MathF.Min(inset, rect.Height / 2));
		return rect;
	}

	/// <summary>Fills and/or outlines a path in logical coordinates with the selected brush and pen, under the ROP2.</summary>
	private void Paint(GraphicsPath path, bool fill, bool stroke)
	{
		if (!this.EnsureTransform() || this.dc.Rop2 == WmfRasterOps.R2Nop)
		{
			return;
		}

		if (fill)
		{
			using Brush? brush = this.CreateBrush(this.dc.Brush);
			if (brush is not null)
			{
				this.Render(path, brush, null);
			}
		}

		if (stroke)
		{
			using Pen? pen = this.CreatePen(this.dc.Pen, out Pen? gaps);
			using (gaps)
			{
				if (gaps is not null)
				{
					this.Render(path, null, gaps);
				}

				if (pen is not null)
				{
					this.Render(path, null, pen);
				}
			}
		}
	}

	private void Render(GraphicsPath path, Brush? brush, Pen? pen)
	{
		int rop2 = this.dc.Rop2;
		if (rop2 != WmfRasterOps.R2CopyPen)
		{
			if (this.CompositeRop2(path, brush, pen, rop2))
			{
				return;
			}

			this.report.Warn($"ROP2 {rop2} needs the destination pixels, which are only available on Bitmap targets; drawn as R2_COPYPEN.");
		}

		if (brush is not null)
		{
			this.graphics.FillPath(brush, path);
		}
		else if (pen is not null)
		{
			this.graphics.DrawPath(pen, path);
		}
	}

	/// <summary>
	/// Creates the GDI+ pen of a logical pen, in logical units. Pens up to one device pixel wide are cosmetic: one
	/// pixel wide with the GDI dash lengths in pixels; wider pens are solid (GDI ignores the dash styles of wide
	/// pens) with the end cap and join of the style flags. In OPAQUE mode the gaps of styled pens take the
	/// background colour (<paramref name="gaps"/>).
	/// </summary>
	private Pen? CreatePen(WmfPen logical, out Pen? gaps)
	{
		gaps = null;
		int style = logical.LineStyle;
		if (style == 5)
		{
			return null;
		}

		Vector2 scale = this.DeviceScale;
		float average = MathF.Max((scale.X + scale.Y) / 2, 1e-6f);
		float deviceWidth = Math.Abs(logical.Width) * scale.X;
		bool cosmetic = deviceWidth <= 1;
		Pen pen = new(this.Resolve(logical.Color), cosmetic ? 1 / average : Math.Abs(logical.Width));
		float[]? pattern = !cosmetic ? null : style switch
		{
			1 => DashPattern,
			2 => DotPattern,
			3 => DashDotPattern,
			4 => DashDotDotPattern,
			8 => AlternatePattern,
			_ => null,
		};

		if (cosmetic)
		{
			pen.StartCap = pen.EndCap = LineCap.Flat;
			pen.LineJoin = LineJoin.Miter;
		}
		else
		{
			pen.StartCap = pen.EndCap = (logical.Style & 0x0F00) switch
			{
				0x0100 => LineCap.Square,
				0x0200 => LineCap.Flat,
				_ => LineCap.Round,
			};
			pen.LineJoin = (logical.Style & 0xF000) switch
			{
				0x1000 => LineJoin.Bevel,
				0x2000 => LineJoin.Miter,
				_ => LineJoin.Round,
			};
			pen.MiterLimit = 10;
		}

		if (pattern is not null)
		{
			pen.DashPattern = pattern;
			if (this.dc.BkMode == WmfDeviceContext.Opaque)
			{
				gaps = new Pen(this.Resolve(this.dc.BkColor), pen.Width) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
			}
		}

		return pen;
	}

	/// <summary>
	/// Creates the GDI+ brush of a logical brush. Hatches and patterns are aligned to device pixels, as in GDI; the
	/// background of hatches is the background colour in OPAQUE mode.
	/// </summary>
	private Brush? CreateBrush(WmfBrush logical)
	{
		switch (logical.Style)
		{
			case 0:
				return new SolidBrush(this.Resolve(logical.Color));
			case 1:
				return null;
			case 2 when logical.Hatch is >= 0 and <= 5:
				return new HatchBrush(
					(HatchStyle)logical.Hatch,
					this.Resolve(logical.Color),
					this.dc.BkMode == WmfDeviceContext.Opaque ? this.Resolve(this.dc.BkColor) : Color.Transparent);
		}

		Bitmap? pattern = logical.GetPatternBitmap((uint)this.Resolve(this.dc.TextColor).ToArgb(), (uint)this.Resolve(this.dc.BkColor).ToArgb());
		if (pattern is null)
		{
			return new SolidBrush(this.Resolve(logical.Color));
		}

		TextureBrush texture = new(pattern, WrapMode.Tile);
		if (Matrix3x2.Invert(this.logicalToDevice, out Matrix3x2 inverse))
		{
			// Texture pixels are device pixels: undo the logical to device mapping.
			using Matrix m = new(inverse);
			texture.Transform = m;
		}

		return texture;
	}
}
