// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <content>
/// Lines, curves, shapes, paths, pens and brushes ([MS-EMF] 2.3.5 drawing records, 2.3.10 path bracket records,
/// 2.2.19 LogPen, 2.2.20 LogPenEx, 2.2.12 LogBrush32).
/// </content>
internal sealed partial class EmfPlayback
{
	/// <summary>The largest pen width, in device pixels, that is stroked.</summary>
	private const float MaxDeviceStroke = 65536;

	// GDI cosmetic pen styles, in device pixels: PS_DASH, PS_DOT, PS_DASHDOT, PS_DASHDOTDOT, PS_ALTERNATE.
	private static readonly float[] DashPattern = { 18, 6 };
	private static readonly float[] DotPattern = { 3, 3 };
	private static readonly float[] DashDotPattern = { 9, 6, 3, 6 };
	private static readonly float[] DashDotDotPattern = { 9, 3, 3, 3, 3, 3 };
	private static readonly float[] AlternatePattern = { 1, 1 };

	/// <summary>Resolves a COLORREF ([MS-EMF] 2.2.8), including palette-relative values, to an opaque colour.</summary>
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

	/// <summary>
	/// Draws a shape in logical coordinates, or adds it to the open path in reference device pixels. Shapes that
	/// continue from the current position (<paramref name="connect"/>) join the last figure of the path.
	/// </summary>
	private void Emit(GraphicsPath shape, bool fill, bool stroke, bool connect = false)
	{
		if (this.pathOpen && this.path is not null)
		{
			if (!this.EnsureTransform())
			{
				return;
			}

			using (Matrix m = new(this.logicalToRef))
			{
				shape.Transform(m);
			}

			if ((long)this.path.PointCount + shape.PointCount > EmfLimits.MaxPoints)
			{
				throw new EmfFormatException("Path too complex.");
			}

			this.path.AddPath(shape, connect);
			return;
		}

		this.Paint(shape, fill, stroke);
	}

	private WmfRecordStatus LineTo(Vector2 to)
	{
		using GraphicsPath shape = new();
		shape.AddLine(this.dc.Position.X, this.dc.Position.Y, to.X, to.Y);
		this.dc.Position = to;
		this.Emit(shape, fill: false, stroke: true, connect: true);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus Rectangle(RectangleF rect)
	{
		rect = this.InsideFrame(rect);
		using GraphicsPath shape = new();
		shape.AddRectangle(rect);
		this.Emit(shape, fill: true, stroke: true);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus Ellipse(RectangleF rect)
	{
		rect = this.InsideFrame(rect);
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath shape = new();
		shape.AddEllipse(rect);
		this.Emit(shape, fill: true, stroke: true);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus RoundRect(RectangleF rect, float cornerWidth, float cornerHeight)
	{
		rect = this.InsideFrame(rect);
		float w = MathF.Min(MathF.Abs(cornerWidth), rect.Width), h = MathF.Min(MathF.Abs(cornerHeight), rect.Height);
		using GraphicsPath shape = new();
		if (w <= 0 || h <= 0)
		{
			shape.AddRectangle(rect);
		}
		else
		{
			shape.AddArc(rect.X, rect.Y, w, h, 180, 90);
			shape.AddArc(rect.Right - w, rect.Y, w, h, 270, 90);
			shape.AddArc(rect.Right - w, rect.Bottom - h, w, h, 0, 90);
			shape.AddArc(rect.X, rect.Bottom - h, w, h, 90, 90);
			shape.CloseFigure();
		}

		this.Emit(shape, fill: true, stroke: true);
		return WmfRecordStatus.Played;
	}

	/// <summary>Returns whether the logical to device mapping flips the y axis (a y-up logical space).</summary>
	private bool IsFlipped()
	{
		this.EnsureTransform();
		return this.logicalToRef.GetDeterminant() < 0;
	}

	/// <summary>
	/// ARC, ARCTO, CHORD and PIE: a bounding box and two radial points. The arc runs in the arc direction (counterclockwise
	/// by default) as seen on the device, from the start radial to the end radial.
	/// </summary>
	private WmfRecordStatus ArcLike(EmfRecordType type, RectangleF rect, Vector2 start, Vector2 end)
	{
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return WmfRecordStatus.Played;
		}

		if (type != EmfRecordType.ArcTo)
		{
			rect = this.InsideFrame(rect);
		}

		float cx = rect.X + (rect.Width / 2), cy = rect.Y + (rect.Height / 2);
		float a0 = MathF.Atan2((start.Y - cy) / rect.Height, (start.X - cx) / rect.Width) * 180 / MathF.PI;
		float a1 = MathF.Atan2((end.Y - cy) / rect.Height, (end.X - cx) / rect.Width) * 180 / MathF.PI;

		// Counterclockwise on a y-down device is a negative GDI+ sweep in y-down logical space, and a positive one when
		// the mapping flips the y axis. AD_CLOCKWISE reverses it.
		bool flipped = this.IsFlipped();
		bool counterclockwise = (this.dc.ArcDirection == 1) != flipped;
		float sweep = counterclockwise ? -Modulo(a0 - a1) : Modulo(a1 - a0);
		if (sweep == 0)
		{
			// Coincident radials draw the complete ellipse.
			sweep = counterclockwise ? -360 : 360;
		}

		using GraphicsPath shape = new();
		using GraphicsPath arc = new();
		arc.AddArc(new RectangleF(-1, -1, 2, 2), a0, sweep);
		using (Matrix toRect = new(rect.Width / 2, 0, 0, rect.Height / 2, cx, cy))
		{
			arc.Transform(toRect);
		}

		if (type == EmfRecordType.ArcTo)
		{
			PointF first = arc.PathPoints[0];
			shape.AddLine(this.dc.Position.X, this.dc.Position.Y, first.X, first.Y);
		}

		shape.AddPath(arc, true);
		if (type == EmfRecordType.Pie)
		{
			shape.AddLine(shape.GetLastPoint(), new PointF(cx, cy));
			shape.CloseFigure();
		}
		else if (type == EmfRecordType.Chord)
		{
			shape.CloseFigure();
		}

		if (type == EmfRecordType.ArcTo)
		{
			PointF last = shape.GetLastPoint();
			this.dc.Position = new Vector2(last.X, last.Y);
		}

		this.Emit(shape, fill: type is EmfRecordType.Chord or EmfRecordType.Pie, stroke: true, connect: type == EmfRecordType.ArcTo);
		return WmfRecordStatus.Played;

		static float Modulo(float angle) => ((angle % 360) + 360) % 360;
	}

	/// <summary>ANGLEARC: a line from the current position to the start of a circular arc, then the arc.</summary>
	private WmfRecordStatus AngleArc(Vector2 center, uint radius, float startAngle, float sweepAngle)
	{
		if (radius > 1 << 24)
		{
			return WmfRecordStatus.Ignored;
		}

		// The angles are counterclockwise in logical space as seen with the y axis up when the mapping flips it.
		float sign = this.IsFlipped() ? 1 : -1;
		float r = radius;
		using GraphicsPath shape = new();
		float a = startAngle * MathF.PI / 180;
		Vector2 first = center + new Vector2(r * MathF.Cos(a), sign * r * MathF.Sin(a));
		shape.AddLine(this.dc.Position.X, this.dc.Position.Y, first.X, first.Y);
		if (r > 0 && sweepAngle != 0)
		{
			shape.AddArc(center.X - r, center.Y - r, 2 * r, 2 * r, sign * startAngle, sign * MathCompat.Clamp(sweepAngle, -3600, 3600));
		}

		PointF last = shape.GetLastPoint();
		this.dc.Position = new Vector2(last.X, last.Y);
		this.Emit(shape, fill: false, stroke: true, connect: true);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus Poly(EmfRecordType type, PointF[] points)
	{
		bool to = type is EmfRecordType.PolyBezierTo or EmfRecordType.PolylineTo or EmfRecordType.PolyBezierTo16 or EmfRecordType.PolylineTo16;
		bool bezier = type is EmfRecordType.PolyBezier or EmfRecordType.PolyBezierTo or EmfRecordType.PolyBezier16 or EmfRecordType.PolyBezierTo16;
		bool closed = type is EmfRecordType.Polygon or EmfRecordType.Polygon16;
		if (to)
		{
			// The figure starts at the current position.
			PointF[] all = new PointF[points.Length + 1];
			all[0] = new PointF(this.dc.Position.X, this.dc.Position.Y);
			points.CopyTo(all, 1);
			points = all;
		}

		if (points.Length < 2)
		{
			return WmfRecordStatus.Played;
		}

		if (bezier)
		{
			// 1 + 3n points; the extra points of an incomplete curve are ignored.
			int usable = 1 + ((points.Length - 1) / 3 * 3);
			if (usable < 4)
			{
				return WmfRecordStatus.Played;
			}

			points = points.AsSpan(0, usable).ToArray();
		}

		if (to)
		{
			PointF last = points[^1];
			this.dc.Position = new Vector2(last.X, last.Y);
		}

		using GraphicsPath shape = new(this.CurrentFillMode);
		if (bezier)
		{
			shape.AddBeziers(points);
		}
		else
		{
			shape.AddLines(points);
		}

		if (closed)
		{
			shape.CloseFigure();
		}

		this.Emit(shape, fill: closed, stroke: true, connect: to);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus PolyPoly(in EmfRecord r, bool closed, bool small)
	{
		// Bounds, NumberOfPolygons, Count, PolygonPointCount[NumberOfPolygons], points.
		uint polygons = r.U32(24);
		uint total = r.U32(28);
		if (polygons > EmfLimits.MaxPoints || total > EmfLimits.MaxPoints || 32 + ((long)polygons * 4) > r.Length)
		{
			throw new EmfFormatException("Invalid polygon count.");
		}

		long sum = 0;
		for (int i = 0; i < polygons; i++)
		{
			sum += r.U32(32 + (i * 4));
		}

		if (sum > total)
		{
			throw new EmfFormatException("Invalid point counts.");
		}

		int offset = 32 + ((int)polygons * 4);
		PointF[] points = ReadPoints(r, offset, total, small);
		using GraphicsPath shape = new(this.CurrentFillMode);
		int index = 0;
		for (int i = 0; i < polygons; i++)
		{
			int count = (int)r.U32(32 + (i * 4));
			if (count >= 2)
			{
				shape.StartFigure();
				shape.AddLines(points.AsSpan(index, count).ToArray());
				if (closed)
				{
					shape.CloseFigure();
				}
			}

			index += count;
		}

		if (shape.PointCount > 0)
		{
			this.Emit(shape, fill: closed, stroke: true);
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus PolyDraw(in EmfRecord r, bool small)
	{
		// Bounds, Count, points[Count], abTypes[Count] (PT_MOVETO 6, PT_LINETO 2, PT_BEZIERTO 4, PT_CLOSEFIGURE 1).
		uint count = r.U32(24);
		PointF[] points = ReadPoints(r, 28, count, small);
		ReadOnlySpan<byte> types = r.Slice(28 + ((int)count * (small ? 4 : 8)), count);
		using GraphicsPath shape = new(this.CurrentFillMode);
		PointF current = new(this.dc.Position.X, this.dc.Position.Y);
		bool figure = false;
		for (int i = 0; i < points.Length; i++)
		{
			int t = types[i] & ~1;
			if (t == 6)
			{
				shape.StartFigure();
				figure = false;
				current = points[i];
			}
			else if (t == 2)
			{
				shape.AddLine(current, points[i]);
				current = points[i];
				figure = true;
			}
			else if (t == 4 && i + 2 < points.Length)
			{
				shape.AddBezier(current, points[i], points[i + 1], points[i + 2]);
				current = points[i + 2];
				i += 2;
				figure = true;
			}
			else
			{
				throw new EmfFormatException("Invalid PolyDraw point type.");
			}

			if ((types[Math.Min(i, types.Length - 1)] & 1) != 0 && figure)
			{
				shape.CloseFigure();
				figure = false;
			}
		}

		this.dc.Position = new Vector2(current.X, current.Y);
		if (shape.PointCount > 0)
		{
			this.Emit(shape, fill: false, stroke: true, connect: true);
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus SetPixel(Vector2 point, uint colorRef)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Played;
		}

		// One device pixel in GDI; when a logical unit covers more than a pixel, the whole unit is filled.
		using SolidBrush brush = new(this.Resolve(colorRef));
		Vector2 scale = this.DeviceScale;
		if (scale.X >= 1 && scale.Y >= 1)
		{
			this.graphics.FillRectangle(brush, point.X, point.Y, 1, 1);
			return WmfRecordStatus.Played;
		}

		Vector2 device = Vector2.Transform(point, this.logicalToTarget);
		this.graphics.ResetTransform();
		this.graphics.FillRectangle(brush, MathF.Floor(device.X), MathF.Floor(device.Y), 1, 1);
		this.graphics.TransformElementsCore = this.logicalToTarget;
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus FloodFill(Vector2 point, uint colorRef, bool surface)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Played;
		}

		using Brush? brush = this.CreateBrush(this.dc.Brush);
		Vector2 device = Vector2.Transform(point, this.logicalToTarget);
		int color = this.Resolve(colorRef).ToArgb() & 0xFFFFFF;
		if (brush is not null && !this.compositor.FloodFill((int)MathF.Floor(device.X), (int)MathF.Floor(device.Y), color, surface, brush, this.logicalToTarget))
		{
			this.report.Warn("Flood fills need the destination pixels, which are only available on Bitmap targets.");
			return WmfRecordStatus.Ignored;
		}

		return WmfRecordStatus.Played;
	}

	/// <summary>FILLPATH, STROKEPATH and STROKEANDFILLPATH: draws the closed path bracket and discards it.</summary>
	private WmfRecordStatus DrawPath(bool fill, bool stroke)
	{
		if (this.pathOpen || this.path is null)
		{
			return WmfRecordStatus.Ignored;
		}

		using GraphicsPath device = this.path;
		this.path = null;
		if (!this.EnsureTransform() || !Matrix3x2.Invert(this.logicalToRef, out Matrix3x2 inverse))
		{
			return WmfRecordStatus.Played;
		}

		// Back to the current logical space, so geometric pens get their logical width and transform.
		using GraphicsPath logical = (GraphicsPath)device.Clone();
		using (Matrix m = new(inverse))
		{
			logical.Transform(m);
		}

		logical.FillMode = this.CurrentFillMode;
		if (fill)
		{
			// Filling closes the open figures.
			logical.CloseAllFigures();
		}

		this.Paint(logical, fill, stroke);
		return WmfRecordStatus.Played;
	}

	/// <summary>WIDENPATH: replaces the path by the outline the current pen would draw.</summary>
	private WmfRecordStatus WidenPath()
	{
		if (this.pathOpen || this.path is null || !this.EnsureTransform() || !Matrix3x2.Invert(this.logicalToRef, out Matrix3x2 inverse))
		{
			return WmfRecordStatus.Ignored;
		}

		using Pen? pen = this.CreatePen(this.dc.Pen, out Pen? gaps);
		gaps?.Dispose();
		if (pen is null)
		{
			return WmfRecordStatus.Ignored;
		}

		using (Matrix m = new(inverse))
		{
			this.path.Transform(m);
		}

		this.path.Widen(pen);
		using (Matrix m = new(this.logicalToRef))
		{
			this.path.Transform(m);
		}

		this.path.FillMode = FillMode.Winding;
		return WmfRecordStatus.Played;
	}

	/// <summary>Shrinks a bounding box so a PS_INSIDEFRAME geometric pen fits inside it.</summary>
	private RectangleF InsideFrame(RectangleF rect)
	{
		EmfPen pen = this.dc.Pen;
		if (pen.LineStyle != 6 || pen.Width <= 1 || !pen.IsGeometric)
		{
			return rect;
		}

		float inset = pen.Width / 2f;
		rect.Inflate(-MathF.Min(inset, rect.Width / 2), -MathF.Min(inset, rect.Height / 2));
		return rect;
	}

	/// <summary>Fills and/or outlines a path in logical coordinates with the selected brush and pen, under the ROP2.</summary>
	private void Paint(GraphicsPath shape, bool fill, bool stroke)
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
				this.Render(shape, brush, null);
			}
		}

		if (stroke)
		{
			using Pen? pen = this.CreatePen(this.dc.Pen, out Pen? gaps);
			using (gaps)
			{
				if (gaps is not null)
				{
					this.Render(shape, null, gaps);
				}

				if (pen is not null)
				{
					this.Render(shape, null, pen);
				}
			}
		}
	}

	private void Render(GraphicsPath shape, Brush? brush, Pen? pen)
	{
		int rop2 = this.dc.Rop2;
		if (rop2 != WmfRasterOps.R2CopyPen)
		{
			if (this.compositor.CompositeRop2(shape, brush, pen, rop2, this.logicalToTarget))
			{
				return;
			}

			this.report.Warn($"ROP2 {rop2} needs the destination pixels, which are only available on Bitmap targets; drawn as R2_COPYPEN.");
		}

		if (brush is not null)
		{
			this.graphics.FillPath(brush, shape);
		}
		else if (pen is not null)
		{
			if (MetafileCompositor.TooManyDashes(shape, pen, this.logicalToTarget))
			{
				this.report.Warn("A dashed line spans too many device pixels; it is drawn solid.");
				pen.DashStyle = DashStyle.Solid;
			}

			this.graphics.DrawPath(pen, shape);
		}
	}

	/// <summary>
	/// Creates the GDI+ pen of a logical pen, in logical units. Cosmetic pens (and geometric pens up to one device pixel
	/// wide) are one pixel wide with the GDI dash lengths in pixels; wider geometric pens get the end cap, join, miter
	/// limit and the dash lengths scaled by the width. In OPAQUE mode the gaps of styled pens take the background
	/// colour (<paramref name="gaps"/>).
	/// </summary>
	private Pen? CreatePen(EmfPen logical, out Pen? gaps)
	{
		gaps = null;
		int style = logical.LineStyle;
		if (style == 5)
		{
			return null;
		}

		Vector2 scale = this.DeviceScale;
		float average = MathF.Max((scale.X + scale.Y) / 2, 1e-6f);
		float deviceWidth = logical.Width * average;
		bool cosmetic = !logical.IsGeometric || deviceWidth <= 1;

		// Widths beyond the size of any target are malformed: clamp them so the stroker stays bounded.
		float width = cosmetic ? 1 / average : MathF.Min(logical.Width, MaxDeviceStroke / average);
		Pen pen;
		Brush? brush = logical.IsGeometric ? this.CreateBrush(new WmfBrush(logical.BrushStyle is 2 or 3 or 5 or 6 ? logical.BrushStyle : 0, logical.Color, logical.Hatch, logical.Pattern)) : null;
		if (brush is not null)
		{
			pen = new Pen(brush, width);
			brush.Dispose();
		}
		else
		{
			pen = new Pen(this.Resolve(logical.Color), width);
		}

		if (cosmetic)
		{
			pen.StartCap = pen.EndCap = LineCap.Flat;
			pen.LineJoin = LineJoin.Miter;
			float[]? pattern = style switch
			{
				1 => DashPattern,
				2 => DotPattern,
				3 => DashDotPattern,
				4 => DashDotDotPattern,
				7 => logical.UserStyle,
				8 => AlternatePattern,
				_ => null,
			};

			if (pattern is not null && IsValidPattern(pattern) && !(logical.IsLogPen && logical.Width > 1))
			{
				pen.DashPattern = pattern;
				if (this.dc.BkMode == EmfDeviceContext.Opaque)
				{
					gaps = new Pen(this.Resolve(this.dc.BkColor), pen.Width) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
				}
			}

			return pen;
		}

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
		pen.MiterLimit = this.dc.MiterLimit;
		if (!logical.IsLogPen)
		{
			// Geometric dash lengths are multiples of the width, as in GDI+; user styles are in logical units.
			switch (style)
			{
				case 1:
					pen.DashStyle = DashStyle.Dash;
					break;
				case 2:
					pen.DashStyle = DashStyle.Dot;
					break;
				case 3:
					pen.DashStyle = DashStyle.DashDot;
					break;
				case 4:
					pen.DashStyle = DashStyle.DashDotDot;
					break;
				case 7 when logical.UserStyle is float[] user && IsValidPattern(user):
					pen.DashPattern = Array.ConvertAll(user, v => MathF.Max(v, 0.01f) / MathF.Max(width, 1e-3f));
					break;
			}

			if (pen.DashStyle != DashStyle.Solid)
			{
				pen.DashCap = pen.StartCap == LineCap.Round ? DashCap.Round : DashCap.Flat;
			}
		}

		return pen;

		static bool IsValidPattern(float[] p)
		{
			float sum = 0;
			foreach (float v in p)
			{
				sum += v;
			}

			return p.Length > 0 && sum > 0;
		}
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
					this.dc.BkMode == EmfDeviceContext.Opaque ? this.Resolve(this.dc.BkColor) : Color.Transparent);
		}

		Bitmap? pattern = logical.GetPatternBitmap((uint)this.Resolve(this.dc.TextColor).ToArgb(), (uint)this.Resolve(this.dc.BkColor).ToArgb());
		if (pattern is null)
		{
			return new SolidBrush(this.Resolve(logical.Color));
		}

		TextureBrush texture = new(pattern, WrapMode.Tile);
		Matrix3x2 origin = Matrix3x2.CreateTranslation(this.dc.BrushOrigin) * this.refToTarget;
		Matrix3x2 patternToDevice = Matrix3x2.CreateTranslation(origin.M31, origin.M32);
		if (Matrix3x2.Invert(this.logicalToTarget, out Matrix3x2 inverse))
		{
			// Texture pixels are device pixels: undo the logical to device mapping.
			using Matrix m = new(patternToDevice * inverse);
			texture.Transform = m;
		}

		return texture;
	}
}
