// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.EmfPlus;

/// <content>
/// The EMF+ drawing records ([MS-EMFPLUS] 2.3.4): shapes, curves, paths, regions, images and text, with the brush
/// given by an object or a colour (S flag), compressed (C) and relative (P) coordinates.
/// </content>
internal sealed partial class EmfPlusPlayback
{
	private const ushort ColorFlag = 0x8000;
	private const ushort CompressedFlag = 0x4000;
	private const ushort RelativeFlag = 0x0800;

	/// <summary>Returns the brush of a BrushId field: a colour (S flag, the caller owns the brush) or an object.</summary>
	private (Brush? Brush, bool Owned) GetBrush(ushort flags, uint value)
	{
		if ((flags & ColorFlag) != 0)
		{
			return (new SolidBrush(Color.FromArgb((int)value)), true);
		}

		return (value < EmfLimits.MaxPlusObjects ? this.objects[value] as Brush : null, false);
	}

	private EmfPlusPen? GetPen(uint id)
	{
		if (id >= EmfLimits.MaxPlusObjects || this.objects[id] is not EmfPlusPen pen)
		{
			return null;
		}

		// Widths beyond the size of any target are malformed: clamp them so the stroker stays bounded.
		Matrix3x2 m = this.WorldToTarget;
		float scale = MathF.Max(new Vector2(m.M11, m.M12).Length(), new Vector2(m.M21, m.M22).Length());
		float width = this.ToWorld(pen.Width, pen.Unit);
		pen.Pen.Width = scale > 0 && MathCompat.IsFinite(scale) ? MathF.Min(width, 65536 / scale) : width;
		return pen;
	}

	private WmfRecordStatus Fill(ushort flags, uint brushId, Action<Brush> fill)
	{
		(Brush? brush, bool owned) = this.GetBrush(flags, brushId);
		if (brush is null)
		{
			return WmfRecordStatus.Ignored;
		}

		try
		{
			if (this.Prepare())
			{
				fill(brush);
			}
		}
		finally
		{
			if (owned)
			{
				brush.Dispose();
			}
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus Stroke(uint penId, GraphicsPath path)
	{
		EmfPlusPen? pen = this.GetPen(penId);
		if (pen is null)
		{
			return WmfRecordStatus.Ignored;
		}

		if (!this.Prepare())
		{
			return WmfRecordStatus.Played;
		}

		if (MetafileCompositor.TooManyDashes(path, pen.Pen, this.graphics.TransformElementsCore))
		{
			// Extreme coordinates: stroke a solid copy rather than millions of dashes.
			this.report.Warn("A dashed line spans too many device pixels; it is drawn solid.");
			using Pen solid = (Pen)pen.Pen.Clone();
			solid.DashStyle = DashStyle.Solid;
			this.graphics.DrawPath(solid, path);
		}
		else
		{
			this.graphics.DrawPath(pen.Pen, path);
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus Clear(Color color)
	{
		if (!this.Prepare())
		{
			return WmfRecordStatus.Played;
		}

		// Clear fills the clip with the colour, alpha included.
		Image target = this.graphics.TargetImage;
		using SolidBrush brush = new(color);
		this.graphics.ResetTransform();
		this.graphics.CompositingMode = CompositingMode.SourceCopy;
		this.graphics.FillRectangle(brush, 0, 0, target.Width, target.Height);
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus FillRects(ushort flags, ref EmfPlusReader r)
	{
		uint brushId = r.U32();
		bool compressed = (flags & CompressedFlag) != 0;
		int count = r.Count(compressed ? 8 : 16, EmfLimits.MaxPoints);
		RectangleF[] rects = new RectangleF[count];
		for (int i = 0; i < count; i++)
		{
			rects[i] = r.Rect(compressed);
		}

		return this.Fill(flags, brushId, brush =>
		{
			foreach (RectangleF rect in rects)
			{
				this.graphics.FillRectangle(brush, rect);
			}
		});
	}

	private WmfRecordStatus DrawRects(ushort flags, ref EmfPlusReader r)
	{
		bool compressed = (flags & CompressedFlag) != 0;
		int count = r.Count(compressed ? 8 : 16, EmfLimits.MaxPoints);
		using GraphicsPath path = new();
		for (int i = 0; i < count; i++)
		{
			path.StartFigure();
			path.AddRectangle(r.Rect(compressed));
		}

		return this.Stroke(flags & 0xFFu, path);
	}

	private WmfRecordStatus FillPolygon(ushort flags, ref EmfPlusReader r)
	{
		uint brushId = r.U32();
		int count = r.Count(1, EmfLimits.MaxPoints);
		PointF[] points = r.Points(count, (flags & CompressedFlag) != 0, (flags & RelativeFlag) != 0);
		if (count < 3)
		{
			return WmfRecordStatus.Played;
		}

		// Flag 0x2000: the winding fill mode, as GDI+ records FillPolygon with FillMode.Winding (the metafiles/record-polygons
		// golden plays it with the winding rule; [MS-EMFPLUS] 2.3.4.18 leaves the bit undocumented, like the W flag of
		// EmfPlusFillClosedCurve).
		FillMode mode = (flags & 0x2000) != 0 ? FillMode.Winding : FillMode.Alternate;
		return this.Fill(flags, brushId, brush => this.graphics.FillPolygon(brush, points, mode));
	}

	private WmfRecordStatus DrawLines(ushort flags, ref EmfPlusReader r)
	{
		int count = r.Count(1, EmfLimits.MaxPoints);
		PointF[] points = r.Points(count, (flags & CompressedFlag) != 0, (flags & RelativeFlag) != 0);
		if (count < 2)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath path = new();
		path.AddLines(points);
		if ((flags & 0x2000) != 0)
		{
			path.CloseFigure();
		}

		return this.Stroke(flags & 0xFFu, path);
	}

	private WmfRecordStatus EllipseLike(EmfPlusRecordKind kind, ushort flags, ref EmfPlusReader r)
	{
		bool fill = kind is EmfPlusRecordKind.FillEllipse or EmfPlusRecordKind.FillPie;
		uint brushId = fill ? r.U32() : 0;
		float startAngle = 0, sweep = 0;
		if (kind is EmfPlusRecordKind.FillPie or EmfPlusRecordKind.DrawPie or EmfPlusRecordKind.DrawArc)
		{
			startAngle = r.F32();
			sweep = MathCompat.Clamp(r.F32(), -3600, 3600);
		}

		RectangleF rect = r.Rect((flags & CompressedFlag) != 0);
		bool ellipse = kind is EmfPlusRecordKind.FillEllipse or EmfPlusRecordKind.DrawEllipse;

		// GDI+ draws an ellipse with a negative width or height (the metafiles/record-ellipses golden), not a pie or arc.
		bool drawable = ellipse
			? rect.Width != 0 && rect.Height != 0 && MathCompat.IsFinite(rect.Width) && MathCompat.IsFinite(rect.Height)
			: rect.Width > 0 && rect.Height > 0;
		if (!drawable)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath path = new();
		switch (kind)
		{
			case EmfPlusRecordKind.FillEllipse:
			case EmfPlusRecordKind.DrawEllipse:
				path.AddEllipse(rect);
				break;
			case EmfPlusRecordKind.DrawArc:
				if (sweep == 0)
				{
					return WmfRecordStatus.Played;
				}

				path.AddArc(rect, startAngle, sweep);
				break;
			default:
				if (sweep == 0)
				{
					return WmfRecordStatus.Played;
				}

				path.AddPie(rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweep);
				break;
		}

		return fill ? this.Fill(flags, brushId, brush => this.graphics.FillPath(brush, path)) : this.Stroke(flags & 0xFFu, path);
	}

	private WmfRecordStatus FillRegion(ushort flags, ref EmfPlusReader r)
	{
		uint brushId = r.U32();
		if (this.GetObject(flags) is not Region region)
		{
			return WmfRecordStatus.Ignored;
		}

		return this.Fill(flags, brushId, brush => this.graphics.FillRegion(brush, region));
	}

	private WmfRecordStatus FillPath(ushort flags, ref EmfPlusReader r)
	{
		uint brushId = r.U32();
		if (this.GetObject(flags) is not GraphicsPath path)
		{
			return WmfRecordStatus.Ignored;
		}

		return this.Fill(flags, brushId, brush => this.graphics.FillPath(brush, path));
	}

	private WmfRecordStatus DrawPath(ushort flags, ref EmfPlusReader r)
	{
		uint penId = r.U32();
		return this.GetObject(flags) is GraphicsPath path ? this.Stroke(penId, path) : WmfRecordStatus.Ignored;
	}

	private WmfRecordStatus StrokeFillPath(ushort flags)
	{
		// Reserved for the GDI+ StrokeFillPath API, which takes the pen and brush of the graphics state SDM does not keep.
		_ = flags;
		this.report.Warn("EmfPlusStrokeFillPath is not supported.");
		return WmfRecordStatus.Ignored;
	}

	private WmfRecordStatus Curve(EmfPlusRecordKind kind, ushort flags, ref EmfPlusReader r)
	{
		bool fill = kind == EmfPlusRecordKind.FillClosedCurve;
		uint brushId = fill ? r.U32() : 0;
		float tension = MathCompat.Clamp(r.F32(), 0, 100);
		int offset = 0, segments = 0;
		if (kind == EmfPlusRecordKind.DrawCurve)
		{
			offset = (int)Math.Min(r.U32(), int.MaxValue);
			segments = (int)Math.Min(r.U32(), int.MaxValue);
		}

		int count = r.Count(1, EmfLimits.MaxPoints);
		PointF[] points = r.Points(count, (flags & CompressedFlag) != 0, kind != EmfPlusRecordKind.DrawCurve && (flags & RelativeFlag) != 0);
		if (count < 2)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath path = new(fill && (flags & 0x2000) != 0 ? FillMode.Winding : FillMode.Alternate);
		if (kind == EmfPlusRecordKind.DrawCurve)
		{
			if (offset >= count - 1 || segments < 1)
			{
				return WmfRecordStatus.Played;
			}

			path.AddCurve(points, offset, Math.Min(segments, count - 1 - offset), tension);
		}
		else
		{
			if (count < 3)
			{
				return WmfRecordStatus.Played;
			}

			path.AddClosedCurve(points, tension);
		}

		return fill ? this.Fill(flags, brushId, brush => this.graphics.FillPath(brush, path)) : this.Stroke(flags & 0xFFu, path);
	}

	private WmfRecordStatus DrawBeziers(ushort flags, ref EmfPlusReader r)
	{
		int count = r.Count(1, EmfLimits.MaxPoints);
		PointF[] points = r.Points(count, (flags & CompressedFlag) != 0, (flags & RelativeFlag) != 0);
		int usable = count < 4 ? 0 : 1 + ((count - 1) / 3 * 3);
		if (usable < 4)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath path = new();
		path.AddBeziers(points.AsSpan(0, usable).ToArray());
		return this.Stroke(flags & 0xFFu, path);
	}

	private WmfRecordStatus DrawImage(EmfPlusRecordKind kind, ushort flags, ref EmfPlusReader r)
	{
		// ImageAttributesID, SrcUnit, SrcRect, then the destination rectangle or three points.
		uint attributesId = r.U32();
		GraphicsUnit srcUnit = EmfPlusObjectReader.ToUnit(r.U32());
		RectangleF src = r.RectF();
		PointF[] destination;
		if (kind == EmfPlusRecordKind.DrawImage)
		{
			RectangleF dst = r.Rect((flags & CompressedFlag) != 0);
			destination = new[] { dst.Location, new PointF(dst.Right, dst.Top), new PointF(dst.Left, dst.Bottom) };
		}
		else
		{
			int count = r.Count(1, 3);
			if (count != 3)
			{
				throw new EmfFormatException("DrawImagePoints needs three points.");
			}

			destination = r.Points(3, (flags & CompressedFlag) != 0, (flags & RelativeFlag) != 0);
		}

		if (this.GetObject(flags) is not Image image)
		{
			return WmfRecordStatus.Ignored;
		}

		if (srcUnit != GraphicsUnit.Pixel && srcUnit != GraphicsUnit.World && image is not Metafile)
		{
			// Source rectangles in physical units: convert with the resolution of the image.
			float kx = this.UnitToInches(srcUnit) * image.HorizontalResolution, ky = this.UnitToInches(srcUnit) * image.VerticalResolution;
			src = new RectangleF(src.X * kx, src.Y * ky, src.Width * kx, src.Height * ky);
		}

		if (src.Width == 0 || src.Height == 0 || !this.Prepare())
		{
			return WmfRecordStatus.Played;
		}

		ImageAttributes? attributes = attributesId < EmfLimits.MaxPlusObjects ? this.objects[attributesId] as ImageAttributes : null;
		this.graphics.DrawImage(image, destination, src, GraphicsUnit.Pixel, attributes);
		return (flags & 0x2000) != 0 && kind == EmfPlusRecordKind.DrawImagePoints ? WmfRecordStatus.Approximated : WmfRecordStatus.Played;
	}

	private float UnitToInches(GraphicsUnit unit) => unit switch
	{
		GraphicsUnit.Point => 1f / 72,
		GraphicsUnit.Inch => 1,
		GraphicsUnit.Document => 1f / 300,
		GraphicsUnit.Millimeter => 1 / 25.4f,
		GraphicsUnit.Display => this.emf.Header.IsVideoDisplay ? 1 / this.dpiX : 0.01f,
		_ => 1 / this.dpiX,
	};

	// The options of CssTextRecord, for the next text.
	private bool isCssText;
	private CssTextOptions? cssTextOptions;

	// The settings of FontTextRecord, for the font of the next text.
	private FontTextRecord fontText;

	private WmfRecordStatus DrawString(ushort flags, ref EmfPlusReader r)
	{
		bool isCss = this.isCssText;
		CssTextOptions? options = this.cssTextOptions;
		this.isCssText = false;
		this.cssTextOptions = null;
		FontTextRecord fontSettings = this.fontText;
		this.fontText = default;

		// BrushId, FormatID, Length, LayoutRect, String.
		uint brushId = r.U32();
		uint formatId = r.U32();
		int length = r.Count(2, EmfLimits.MaxTextLength);
		RectangleF layout = r.RectF();
		string text = r.String(length);
		if (this.GetObject(flags) is not EmfPlusFont plusFont)
		{
			return WmfRecordStatus.Ignored;
		}

		StringFormat? format = formatId < EmfLimits.MaxPlusObjects ? this.objects[formatId] as StringFormat : null;
		Font font = plusFont.GetFont(this.ToWorld(plusFont.EmSize, plusFont.Unit), fontSettings);
		TextLayoutMode? mode = this.graphics.TextLayoutModeOverride;
		CssTextOptions? before = this.graphics.CssTextOptionsSnapshot;
		if (isCss)
		{
			this.graphics.TextLayoutModeOverride = TextLayoutMode.Css;
			this.graphics.CssTextOptionsSnapshot = options;
		}

		try
		{
			return this.Fill(flags, brushId, brush =>
			{
				if (layout.Width <= 0 && layout.Height <= 0)
				{
					this.graphics.DrawString(text, font, brush, layout.Location, format);
				}
				else
				{
					this.graphics.DrawString(text, font, brush, layout, format);
				}
			});
		}
		finally
		{
			this.graphics.TextLayoutModeOverride = mode;
			this.graphics.CssTextOptionsSnapshot = before;
		}
	}

	private WmfRecordStatus DrawDriverString(ushort flags, ref EmfPlusReader r)
	{
		// BrushId, DriverStringOptionsFlags, MatrixPresent, GlyphCount, Glyphs, GlyphPos, [TransformMatrix].
		uint brushId = r.U32();
		uint options = r.U32();
		uint matrixPresent = r.U32();
		int count = r.Count(10, EmfLimits.MaxTextLength);
		char[] glyphs = new char[count];
		for (int i = 0; i < count; i++)
		{
			glyphs[i] = (char)r.U16();
		}

		PointF[] positions = r.Points(count, false, false);
		Matrix3x2 matrix = matrixPresent != 0 ? r.Matrix() : Matrix3x2.Identity;
		if (this.GetObject(flags) is not EmfPlusFont plusFont || count == 0)
		{
			return WmfRecordStatus.Ignored;
		}

		if ((options & 1) == 0)
		{
			// Without DriverStringOptionsCmapLookup the values are glyph indexes of the recording font.
			this.report.Warn("EmfPlusDrawDriverString with glyph indexes (no DriverStringOptionsCmapLookup) is not supported.");
			return WmfRecordStatus.Ignored;
		}

		float em = this.ToWorld(plusFont.EmSize, plusFont.Unit);
		Font font = plusFont.GetFont(em);
		FontFamily family = plusFont.Family;
		float ascent = em * family.GetCellAscent(plusFont.Style) / family.GetEmHeight(plusFont.Style);
		bool realized = (options & 4) != 0;
		bool vertical = (options & 2) != 0;
		if (!IsUsable(matrix))
		{
			matrix = Matrix3x2.Identity;
		}

		return this.Fill(flags, brushId, brush =>
		{
			this.graphics.TransformElementsCore = matrix * this.graphics.TransformElementsCore;
			PointF position = positions[0];
			for (int i = 0; i < count; i++)
			{
				string s = glyphs[i].ToString();
				PointF at = realized ? position : positions[i];
				if (!char.IsWhiteSpace(glyphs[i]))
				{
					this.graphics.DrawString(s, font, brush, at.X, at.Y - ascent, this.TypographicFormat);
				}

				if (realized)
				{
					float advance = this.graphics.MeasureString(s, font, PointF.Empty, this.TypographicFormat).Width;
					position = vertical ? new PointF(position.X, position.Y + em) : new PointF(position.X + advance, position.Y);
				}
			}
		});
	}
}
