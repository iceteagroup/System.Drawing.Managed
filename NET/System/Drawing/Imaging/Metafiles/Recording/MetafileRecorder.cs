// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Text;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Recording;

/// <summary>
/// Records the drawing of a <see cref="Graphics"/> as EMF+ records ([MS-EMFPLUS]) and assembles them into an EMF+ only
/// enhanced metafile ([MS-EMF]): EMR_HEADER, the EmfPlusHeader as the first record of the first EMR_COMMENT, the EMF+
/// records in EMR_COMMENT records, EmfPlusEndOfFile and EMR_EOF.
/// </summary>
/// <remarks>
/// <para>
/// The coordinates of the records are world coordinates. As GDI+ records (the metafiles/record-* corpus goldens of
/// GDI+ 10.0.26100), every call is written when it happens, in the order of the calls: a setter of a rendering setting
/// or of the page unit or scale writes its record when it changes the value the graphics keeps (none when a Restore or
/// EndContainer changes it: the player restores it); the world transformation is written as the operation that was
/// called (Translate, Scale, Rotate, Multiply, Set, Reset); clipping as SetClipRect, SetClipPath or SetClipRegion after
/// the overload that was called; Save, Restore and containers as their records (a restore of a state that is no longer
/// open writes nothing); a drawing call writes the objects it uses, then its record.
/// </para>
/// <para>
/// Objects (brushes, pens, paths, regions, images, fonts, string formats and image attributes) are serialized and
/// kept in the 64 entries of the EMF+ object table: an object with the same serialization as one in the table is not
/// written again, and new objects replace the least recently used entry. Objects larger than one record are written
/// as continued EmfPlusObject records. Solid brushes are written as colours (the S flag) rather than objects.
/// </para>
/// <para>
/// A recorder belongs to one <see cref="Graphics"/> and is not thread-safe; it shares no state with other recorders.
/// </para>
/// </remarks>
internal sealed class MetafileRecorder : GraphicsRecorder
{
	/// <summary>The width of the reference device in pixels (a 96 dpi video display).</summary>
	public const int ReferenceWidth = 1920;

	/// <summary>The height of the reference device in pixels.</summary>
	public const int ReferenceHeight = 1440;

	/// <summary>The width of the reference device in millimeters (exactly 96 dpi).</summary>
	public const int ReferenceWidthMm = 508;

	/// <summary>The height of the reference device in millimeters (exactly 96 dpi).</summary>
	public const int ReferenceHeightMm = 381;

	/// <summary>The resolution of the reference device.</summary>
	public const float ReferenceDpi = 96F;

	/// <summary>The maximum size of the data of one EmfPlusObject record; larger objects are continued.</summary>
	internal const int MaxObjectChunk = 32 * 1024;

	/// <summary>The size above which the EMF+ records go into a new EMR_COMMENT.</summary>
	private const int MaxCommentData = 60 * 1024;

	private const int ObjectSlots = 64;

	private readonly EmfPlusBuffer records = new(4096);
	private readonly EmfPlusBuffer scratch = new(256);
	private readonly Slot[] slots = new Slot[ObjectSlots];
	private readonly List<(object Token, uint Index, bool Container)> stack = new();
	private readonly EmfType type;
	private readonly EmfGdiWriter? gdi;
	private long useClock;
	private uint nextStateIndex;
	private RectangleF bounds;
	private bool hasBounds;
	private int recordCount;

	/// <summary>
	/// Initializes a new instance of the <see cref="MetafileRecorder"/> class that records against the 96 dpi reference
	/// display.
	/// </summary>
	public MetafileRecorder()
		: this(MetafileReferenceDevice.Display)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MetafileRecorder"/> class.
	/// </summary>
	/// <param name="device">The reference device.</param>
	public MetafileRecorder(MetafileReferenceDevice device)
		: this(device, EmfType.EmfPlusOnly, false)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="MetafileRecorder"/> class.
	/// </summary>
	/// <param name="device">The reference device.</param>
	/// <param name="type">The EmfType: <see cref="EmfType.EmfOnly"/> and <see cref="EmfType.EmfPlusDual"/> also write the
	/// GDI records (<see cref="EmfGdiWriter"/>).</param>
	/// <param name="whitePage">Whether the drawing lands on white paper (a printed page).</param>
	public MetafileRecorder(MetafileReferenceDevice device, EmfType type, bool whitePage)
	{
		this.Device = device;
		this.type = type;
		this.gdi = type is EmfType.EmfOnly or EmfType.EmfPlusDual ? new EmfGdiWriter(device, whitePage) : null;
	}

	/// <summary>The EMF+ object types ([MS-EMFPLUS] 2.1.1.22).</summary>
	private enum ObjectKind
	{
		Brush = 1,
		Pen = 2,
		Path = 3,
		Region = 4,
		Image = 5,
		Font = 6,
		StringFormat = 7,
		ImageAttributes = 8,
	}

	/// <summary>Gets the reference device.</summary>
	public MetafileReferenceDevice Device { get; }

	/// <summary>Gets the writer of the GDI records, or <see langword="null"/> for an EMF+ only metafile.</summary>
	public EmfGdiWriter? Gdi => this.gdi;

	/// <summary>Gets the number of EMF+ records written so far (the header excluded).</summary>
	public int RecordCount => this.recordCount;

	/// <summary>Gets the bounds of the drawing in reference device pixels, or <see langword="null"/> when nothing was drawn.</summary>
	public RectangleF? Bounds => this.hasBounds ? this.bounds : null;

	/// <summary>Gets the EMF+ records written so far.</summary>
	internal ReadOnlySpan<byte> Records => this.records.Span;

	// ---------------------------------------------------------------- state

	/// <summary>Records a change of <see cref="Graphics.SmoothingMode"/> (EmfPlusSetAntiAliasMode).</summary>
	/// <param name="mode">The new mode.</param>
	public override void SetSmoothingMode(SmoothingMode mode)
	{
		bool antialias = mode is SmoothingMode.AntiAlias or SmoothingMode.HighQuality;
		this.Empty(EmfPlusRecordKind.SetAntiAliasMode, (ushort)((((int)mode & 0x7F) << 1) | (antialias ? 1 : 0)));
	}

	/// <summary>Records a change of <see cref="Graphics.TextRenderingHint"/>.</summary>
	/// <param name="hint">The new hint.</param>
	public override void SetTextRenderingHint(TextRenderingHint hint) => this.Empty(EmfPlusRecordKind.SetTextRenderingHint, (ushort)hint);

	/// <summary>Records a change of <see cref="Graphics.TextContrast"/>.</summary>
	/// <param name="contrast">The new contrast.</param>
	public override void SetTextContrast(int contrast) => this.Empty(EmfPlusRecordKind.SetTextContrast, (ushort)contrast);

	/// <summary>Records a change of <see cref="Graphics.InterpolationMode"/>.</summary>
	/// <param name="mode">The new mode.</param>
	public override void SetInterpolationMode(InterpolationMode mode) => this.Empty(EmfPlusRecordKind.SetInterpolationMode, (ushort)mode);

	/// <summary>Records a change of <see cref="Graphics.PixelOffsetMode"/>.</summary>
	/// <param name="mode">The new mode.</param>
	public override void SetPixelOffsetMode(PixelOffsetMode mode) => this.Empty(EmfPlusRecordKind.SetPixelOffsetMode, (ushort)mode);

	/// <summary>Records a change of <see cref="Graphics.CompositingMode"/>.</summary>
	/// <param name="mode">The new mode.</param>
	public override void SetCompositingMode(CompositingMode mode) => this.Empty(EmfPlusRecordKind.SetCompositingMode, (ushort)mode);

	/// <summary>Records a change of <see cref="Graphics.CompositingQuality"/>.</summary>
	/// <param name="quality">The new quality.</param>
	public override void SetCompositingQuality(CompositingQuality quality) => this.Empty(EmfPlusRecordKind.SetCompositingQuality, (ushort)quality);

	/// <summary>Records a change of <see cref="Graphics.RenderingOrigin"/>.</summary>
	/// <param name="origin">The new origin.</param>
	public override void SetRenderingOrigin(Point origin)
	{
		int at = this.Begin(EmfPlusRecordKind.SetRenderingOrigin, 0);
		this.records.I32(origin.X);
		this.records.I32(origin.Y);
		this.End(at);
	}

	/// <summary>Records a change of <see cref="Graphics.PageUnit"/> or <see cref="Graphics.PageScale"/> (EmfPlusSetPageTransform).</summary>
	/// <param name="unit">The page unit.</param>
	/// <param name="scale">The page scale.</param>
	public override void SetPageTransform(GraphicsUnit unit, float scale)
	{
		// SDM ignores the page scale with the Display unit; the player would apply it, so it is written as 1.
		int at = this.Begin(EmfPlusRecordKind.SetPageTransform, (ushort)unit);
		this.records.F32(unit == GraphicsUnit.Display ? 1F : scale);
		this.End(at);
	}

	/// <summary>Records <see cref="Graphics.AddMetafileComment"/> (EmfPlusComment: private data, padded to 4 bytes).</summary>
	/// <param name="data">The data of the comment.</param>
	public override void Comment(ReadOnlySpan<byte> data)
	{
		int at = this.Begin(EmfPlusRecordKind.Comment, 0);
		this.records.Bytes(data);
		this.End(at);
	}

	/// <summary>Records <see cref="Graphics.ResetTransform"/> (EmfPlusResetWorldTransform).</summary>
	public override void ResetWorldTransform() => this.Empty(EmfPlusRecordKind.ResetWorldTransform, 0);

	/// <summary>Records the <see cref="Graphics.Transform"/> setter (EmfPlusSetWorldTransform).</summary>
	/// <param name="matrix">The new world transformation.</param>
	public override void SetWorldTransform(Matrix3x2 matrix)
	{
		int at = this.Begin(EmfPlusRecordKind.SetWorldTransform, 0);
		this.records.Matrix(matrix);
		this.End(at);
	}

	/// <summary>Records <see cref="Graphics.MultiplyTransform(Drawing2D.Matrix, MatrixOrder)"/> (EmfPlusMultiplyWorldTransform).</summary>
	/// <param name="matrix">The matrix.</param>
	/// <param name="order">The order (the A flag for append).</param>
	public override void MultiplyWorldTransform(Matrix3x2 matrix, MatrixOrder order)
	{
		int at = this.Begin(EmfPlusRecordKind.MultiplyWorldTransform, AppendFlag(order));
		this.records.Matrix(matrix);
		this.End(at);
	}

	/// <summary>Records <see cref="Graphics.TranslateTransform(float, float, MatrixOrder)"/> (EmfPlusTranslateWorldTransform).</summary>
	/// <param name="dx">The x offset.</param>
	/// <param name="dy">The y offset.</param>
	/// <param name="order">The order (the A flag for append).</param>
	public override void TranslateWorldTransform(float dx, float dy, MatrixOrder order)
	{
		int at = this.Begin(EmfPlusRecordKind.TranslateWorldTransform, AppendFlag(order));
		this.records.F32(dx);
		this.records.F32(dy);
		this.End(at);
	}

	/// <summary>Records <see cref="Graphics.ScaleTransform(float, float, MatrixOrder)"/> (EmfPlusScaleWorldTransform).</summary>
	/// <param name="sx">The x scale.</param>
	/// <param name="sy">The y scale.</param>
	/// <param name="order">The order (the A flag for append).</param>
	public override void ScaleWorldTransform(float sx, float sy, MatrixOrder order)
	{
		int at = this.Begin(EmfPlusRecordKind.ScaleWorldTransform, AppendFlag(order));
		this.records.F32(sx);
		this.records.F32(sy);
		this.End(at);
	}

	/// <summary>Records <see cref="Graphics.RotateTransform(float, MatrixOrder)"/> (EmfPlusRotateWorldTransform).</summary>
	/// <param name="angle">The angle in degrees.</param>
	/// <param name="order">The order (the A flag for append).</param>
	public override void RotateWorldTransform(float angle, MatrixOrder order)
	{
		int at = this.Begin(EmfPlusRecordKind.RotateWorldTransform, AppendFlag(order));
		this.records.F32(angle);
		this.End(at);
	}

	/// <summary>Records <see cref="Graphics.Save"/>.</summary>
	/// <param name="token">The state token.</param>
	public override void Save(object token)
	{
		uint index = this.nextStateIndex++;
		this.stack.Add((token, index, false));
		int at = this.Begin(EmfPlusRecordKind.Save, 0);
		this.records.U32(index);
		this.End(at);
	}

	/// <summary>
	/// Records <see cref="Graphics.Restore"/> or <see cref="Graphics.EndContainer"/>; a token that is not open (unknown
	/// or already closed by the restore of an earlier state) writes nothing, as GDI+.
	/// </summary>
	/// <param name="token">The state or container token.</param>
	public override void Restore(object token)
	{
		int at = this.stack.FindLastIndex(e => ReferenceEquals(e.Token, token));
		if (at < 0)
		{
			return;
		}

		(object _, uint index, bool container) = this.stack[at];
		this.stack.RemoveRange(at, this.stack.Count - at);
		int record = this.Begin(container ? EmfPlusRecordKind.EndContainer : EmfPlusRecordKind.Restore, 0);
		this.records.U32(index);
		this.End(record);
	}

	/// <summary>
	/// Records <see cref="Graphics.BeginContainer()"/> (EmfPlusBeginContainerNoParams), or the overloads with a mapping
	/// (EmfPlusBeginContainer, [MS-EMFPLUS] 2.3.7.1): the rectangles and the unit as the caller gave them. GDI+ plays
	/// the destination in the world units of the parent and the source in its unit converted to pixels, as
	/// <see cref="Graphics.BeginContainer(RectangleF, RectangleF, GraphicsUnit)"/> draws.
	/// </summary>
	/// <param name="token">The container token.</param>
	/// <param name="mapping">The rectangles and unit given to BeginContainer, or <see langword="null"/> for none.</param>
	public override void BeginContainer(object token, (RectangleF Dst, RectangleF Src, GraphicsUnit Unit)? mapping)
	{
		uint index = this.nextStateIndex++;
		this.stack.Add((token, index, true));
		if (mapping is not var (dst, src, unit))
		{
			int at = this.Begin(EmfPlusRecordKind.BeginContainerNoParams, 0);
			this.records.U32(index);
			this.End(at);
		}
		else
		{
			int at = this.Begin(EmfPlusRecordKind.BeginContainer, (ushort)unit);
			this.records.RectF(dst);
			this.records.RectF(src);
			this.records.U32(index);
			this.End(at);
		}
	}

	// ---------------------------------------------------------------- clipping

	/// <summary>Records <see cref="Graphics.ResetClip"/>.</summary>
	public override void ResetClip() => this.Empty(EmfPlusRecordKind.ResetClip, 0);

	/// <summary>Records SetClip, IntersectClip and ExcludeClip with a rectangle (EmfPlusSetClipRect).</summary>
	/// <param name="rect">The rectangle, in world coordinates.</param>
	/// <param name="mode">The combine mode.</param>
	public override void SetClipRect(RectangleF rect, CombineMode mode)
	{
		int at = this.Begin(EmfPlusRecordKind.SetClipRect, CombineFlags(mode));
		this.records.RectF(rect);
		this.End(at);
	}

	/// <summary>Records SetClip with a path (a path object and EmfPlusSetClipPath).</summary>
	/// <param name="path">The path, in world coordinates.</param>
	/// <param name="mode">The combine mode.</param>
	public override void SetClipPath(GraphicsPath path, CombineMode mode)
	{
		PathGeometry geometry = path.ToGeometry();
		PathData data = new(geometry.Points, geometry.Types, geometry.FillRule == FillRule.NonZero);
		int id = this.UseObject(ObjectKind.Path, data.Write);
		this.Empty(EmfPlusRecordKind.SetClipPath, (ushort)(CombineFlags(mode) | id));
	}

	/// <summary>Records SetClip, IntersectClip and ExcludeClip with a region and the Clip setter (a region object and EmfPlusSetClipRegion).</summary>
	/// <param name="region">The region, in world coordinates.</param>
	/// <param name="mode">The combine mode.</param>
	public override void SetClipRegion(Region region, CombineMode mode)
	{
		int id = this.UseObject(ObjectKind.Region, b => EmfPlusObjectWriter.WriteRegion(b, region));
		this.Empty(EmfPlusRecordKind.SetClipRegion, (ushort)(CombineFlags(mode) | id));
	}

	/// <summary>Records a change of the clip by a region in device coordinates (SetClip with another graphics).</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="deviceRegion">The region, in reference device pixels.</param>
	/// <param name="mode">The combine mode.</param>
	public override void SetDeviceClip(Graphics g, Region deviceRegion, CombineMode mode)
	{
		if (deviceRegion.IsInfiniteNode && mode is CombineMode.Replace)
		{
			this.ResetClip();
			return;
		}

		using Region world = deviceRegion.Clone();
		if (Matrix3x2.Invert(g.GetWorldToDevice(), out Matrix3x2 inverse))
		{
			world.Transform(inverse);
		}

		this.SetClipRegion(world, mode);
	}

	/// <summary>Records <see cref="Graphics.TranslateClip(float, float)"/>.</summary>
	/// <param name="dx">The x offset in world units.</param>
	/// <param name="dy">The y offset in world units.</param>
	public override void OffsetClip(float dx, float dy)
	{
		int at = this.Begin(EmfPlusRecordKind.OffsetClip, 0);
		this.records.F32(dx);
		this.records.F32(dy);
		this.End(at);
	}

	// ---------------------------------------------------------------- drawing

	/// <summary>Records <see cref="Graphics.Clear"/>.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="color">The colour.</param>
	public override void Clear(Graphics g, Color color)
	{
		int at = this.Begin(EmfPlusRecordKind.Clear, 0);
		this.records.Argb(color);
		this.End(at);
		RectangleF surface = g.SurfaceBounds;
		Region clip = g.EffectiveClip;
		this.AddDeviceBounds(clip.IsInfiniteNode ? surface : RectangleF.Intersect(surface, clip.GetBounds()));
		this.gdi?.Clear(g, color);
	}

	/// <summary>Records FillRectangle(s) as EmfPlusFillRects.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="rects">The rectangles.</param>
	public override void FillRects(Graphics g, Brush brush, ReadOnlySpan<RectangleF> rects)
	{
		(ushort flags, uint brushId) = this.PrepareFill(g, brush);
		int at = this.Begin(EmfPlusRecordKind.FillRects, flags);
		this.records.U32(brushId);
		this.records.I32(rects.Length);
		foreach (RectangleF r in rects)
		{
			this.records.RectF(r);
			this.AddRectBounds(g, r, 0);
		}

		this.End(at);
		if (this.gdi is { } gdi)
		{
			(PointF[] points, byte[] types) = RectanglePath(rects);
			gdi.Fill(g, brush, points, types, true);
		}
	}

	/// <summary>Records DrawRectangle(s) as EmfPlusDrawRects.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="rects">The rectangles.</param>
	public override void DrawRects(Graphics g, Pen pen, ReadOnlySpan<RectangleF> rects)
	{
		int penId = this.PrepareStroke(g, pen);
		int at = this.Begin(EmfPlusRecordKind.DrawRects, (ushort)penId);
		this.records.I32(rects.Length);
		float inflate = StrokeInflate(pen);
		foreach (RectangleF r in rects)
		{
			this.records.RectF(r);
			this.AddRectBounds(g, r, inflate);
		}

		this.End(at);
		if (this.gdi is { } gdi)
		{
			(PointF[] points, byte[] types) = RectanglePath(rects);
			gdi.Stroke(g, pen, points, types);
		}
	}

	/// <summary>Records FillPolygon as EmfPlusFillPolygon.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="points">The points.</param>
	/// <param name="winding">
	/// Whether the polygon is filled with the winding rule: flag 0x2000, as in EmfPlusFillClosedCurve (GDI+ records
	/// FillPolygon with FillMode.Winding as EmfPlusFillPolygon and plays it with the winding rule: the metafiles/record-polygons
	/// golden).
	/// </param>
	public override void FillPolygon(Graphics g, Brush brush, ReadOnlySpan<PointF> points, bool winding)
	{
		(ushort flags, uint brushId) = this.PrepareFill(g, brush);
		int at = this.Begin(EmfPlusRecordKind.FillPolygon, (ushort)(flags | (winding ? 0x2000 : 0)));
		this.records.U32(brushId);
		this.WritePoints(points);
		this.End(at);
		this.AddPointBounds(g, points, 0);
		this.gdi?.Fill(g, brush, points, PolygonTypes(points.Length, true), winding);
	}

	/// <summary>Records DrawLine(s) and DrawPolygon (<paramref name="closed"/>) as EmfPlusDrawLines.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="closed">Whether the figure is closed (the L flag).</param>
	public override void DrawLines(Graphics g, Pen pen, ReadOnlySpan<PointF> points, bool closed)
	{
		int penId = this.PrepareStroke(g, pen);
		int at = this.Begin(EmfPlusRecordKind.DrawLines, (ushort)(penId | (closed ? 0x2000 : 0)));
		this.WritePoints(points);
		this.End(at);
		this.AddPointBounds(g, points, StrokeInflate(pen));
		this.gdi?.Stroke(g, pen, points, PolygonTypes(points.Length, closed));
	}

	/// <summary>Records FillEllipse, FillPie (with angles), DrawEllipse, DrawPie and DrawArc.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="kind">The record type.</param>
	/// <param name="brush">The brush of a fill, or <see langword="null"/>.</param>
	/// <param name="pen">The pen of a stroke, or <see langword="null"/>.</param>
	/// <param name="rect">The bounding rectangle of the ellipse.</param>
	/// <param name="startAngle">The start angle (pies and arcs).</param>
	/// <param name="sweepAngle">The sweep angle (pies and arcs).</param>
	public override void Ellipse(Graphics g, EmfPlusRecordKind kind, Brush? brush, Pen? pen, RectangleF rect, float startAngle, float sweepAngle)
	{
		ushort flags;
		uint brushId = 0;
		if (brush is not null)
		{
			(flags, brushId) = this.PrepareFill(g, brush);
		}
		else
		{
			flags = (ushort)this.PrepareStroke(g, pen!);
		}

		int at = this.Begin(kind, flags);
		if (brush is not null)
		{
			this.records.U32(brushId);
		}

		if (kind is EmfPlusRecordKind.FillPie or EmfPlusRecordKind.DrawPie or EmfPlusRecordKind.DrawArc)
		{
			this.records.F32(startAngle);
			this.records.F32(sweepAngle);
		}

		this.records.RectF(rect);
		this.End(at);
		this.AddRectBounds(g, rect, pen is null ? 0 : StrokeInflate(pen));
		if (this.gdi is { } gdi)
		{
			using GraphicsPath path = new();
			switch (kind)
			{
				case EmfPlusRecordKind.FillPie or EmfPlusRecordKind.DrawPie:
					path.AddPie(rect.X, rect.Y, rect.Width, rect.Height, startAngle, sweepAngle);
					break;
				case EmfPlusRecordKind.DrawArc:
					path.AddArc(rect, startAngle, sweepAngle);
					break;
				default:
					path.AddEllipse(rect);
					break;
			}

			this.GdiPath(g, brush, pen, path);
		}
	}

	/// <summary>Records DrawBezier(s) as EmfPlusDrawBeziers.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points (1 + 3n).</param>
	public override void DrawBeziers(Graphics g, Pen pen, ReadOnlySpan<PointF> points)
	{
		int penId = this.PrepareStroke(g, pen);
		int at = this.Begin(EmfPlusRecordKind.DrawBeziers, (ushort)penId);
		this.WritePoints(points);
		this.End(at);
		this.AddPointBounds(g, points, StrokeInflate(pen));
		if (this.gdi is { } gdi && points.Length >= 4)
		{
			using GraphicsPath path = new();
			path.AddBeziers(points.ToArray());
			this.GdiPath(g, null, pen, path);
		}
	}

	/// <summary>Records DrawCurve as EmfPlusDrawCurve.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points.</param>
	/// <param name="offset">The first point of the curve.</param>
	/// <param name="segments">The number of segments.</param>
	/// <param name="tension">The tension.</param>
	/// <param name="path">The path SDM draws (for the bounds).</param>
	public override void DrawCurve(Graphics g, Pen pen, ReadOnlySpan<PointF> points, int offset, int segments, float tension, GraphicsPath path)
	{
		int penId = this.PrepareStroke(g, pen);
		int at = this.Begin(EmfPlusRecordKind.DrawCurve, (ushort)penId);
		this.records.F32(tension);
		this.records.I32(offset);
		this.records.I32(segments);
		this.WritePoints(points);
		this.End(at);
		this.AddPathBounds(g, path, StrokeInflate(pen));
		this.GdiPath(g, null, pen, path);
	}

	/// <summary>Records DrawClosedCurve or FillClosedCurve.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="brush">The brush of a fill, or <see langword="null"/>.</param>
	/// <param name="pen">The pen of a stroke, or <see langword="null"/>.</param>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension.</param>
	/// <param name="winding">Whether a fill uses the winding rule (the W flag).</param>
	/// <param name="path">The path SDM draws (for the bounds).</param>
	public override void ClosedCurve(Graphics g, Brush? brush, Pen? pen, ReadOnlySpan<PointF> points, float tension, bool winding, GraphicsPath path)
	{
		ushort flags;
		uint brushId = 0;
		if (brush is not null)
		{
			(flags, brushId) = this.PrepareFill(g, brush);
			flags |= (ushort)(winding ? 0x2000 : 0);
		}
		else
		{
			flags = (ushort)this.PrepareStroke(g, pen!);
		}

		int at = this.Begin(brush is null ? EmfPlusRecordKind.DrawClosedCurve : EmfPlusRecordKind.FillClosedCurve, flags);
		if (brush is not null)
		{
			this.records.U32(brushId);
		}

		this.records.F32(tension);
		this.WritePoints(points);
		this.End(at);
		this.AddPathBounds(g, path, pen is null ? 0 : StrokeInflate(pen));
		this.GdiPath(g, brush, pen, path);
	}

	/// <summary>Records a fill of path geometry as EmfPlusFillPath.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="points">The points of the path.</param>
	/// <param name="types">The point types.</param>
	/// <param name="winding">Whether the path is filled with the winding rule.</param>
	public override void FillPath(Graphics g, Brush brush, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding)
	{
		(ushort flags, uint brushId) = this.PrepareFill(g, brush);
		PathData path = new(points, types, winding);
		int pathId = this.UseObject(ObjectKind.Path, path.Write);
		int at = this.Begin(EmfPlusRecordKind.FillPath, (ushort)(flags | pathId));
		this.records.U32(brushId);
		this.End(at);
		this.AddPointBounds(g, points, 0);
		this.gdi?.Fill(g, brush, points, types, winding);
	}

	/// <summary>Records a stroke of path geometry as EmfPlusDrawPath.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="pen">The pen.</param>
	/// <param name="points">The points of the path.</param>
	/// <param name="types">The point types.</param>
	/// <param name="winding">Whether the path uses the winding rule.</param>
	public override void DrawPath(Graphics g, Pen pen, ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding)
	{
		int penId = this.PrepareStroke(g, pen);
		PathData path = new(points, types, winding);
		int pathId = this.UseObject(ObjectKind.Path, path.Write);
		int at = this.Begin(EmfPlusRecordKind.DrawPath, (ushort)pathId);
		this.records.U32((uint)penId);
		this.End(at);
		this.AddPointBounds(g, points, StrokeInflate(pen));
		this.gdi?.Stroke(g, pen, points, types);
	}

	/// <summary>Records FillRegion as EmfPlusFillRegion.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="region">The region.</param>
	public override void FillRegion(Graphics g, Brush brush, Region region)
	{
		(ushort flags, uint brushId) = this.PrepareFill(g, brush);
		int regionId = this.UseObject(ObjectKind.Region, b => EmfPlusObjectWriter.WriteRegion(b, region));
		int at = this.Begin(EmfPlusRecordKind.FillRegion, (ushort)(flags | regionId));
		this.records.U32(brushId);
		this.End(at);
		if (!region.IsInfiniteNode)
		{
			this.AddRectBounds(g, region.GetBounds(), 0);
		}
		else
		{
			this.AddDeviceBounds(g.SurfaceBounds);
		}

		this.gdi?.FillRegion(g, brush, region);
	}

	/// <summary>Records DrawString as EmfPlusDrawString.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="brush">The brush.</param>
	/// <param name="layout">The layout rectangle (empty size: a point).</param>
	/// <param name="format">The format, or <see langword="null"/>.</param>
	public override void DrawString(Graphics g, string text, Font font, Brush brush, RectangleF layout, StringFormat? format)
	{
		(ushort flags, uint brushId) = this.PrepareFill(g, brush);
		int fontId = this.UseObject(ObjectKind.Font, b => EmfPlusObjectWriter.WriteFont(b, font));

		// GDI+ writes no string format object for a DrawString without a format (the record-text golden).
		uint formatId = format is null
			? EmfPlusObjectWriter.NoObject
			: (uint)this.UseObject(ObjectKind.StringFormat, b => EmfPlusObjectWriter.WriteStringFormat(b, format));
		StringFormat? defaultFormat = format is null ? new StringFormat() : null;
		StringFormat used = format ?? defaultFormat!;
		if (g.TextLayoutModeOverride == TextLayoutMode.Css)
		{
			// GDI+ has no record for the CSS layout: a comment for our playback, which others skip.
			this.Comment(CssTextRecord.Write(g.CssTextOptionsSnapshot, TextLayoutBridge.GetUnitsPerCssPixel(font, g.GetEmSize(font))));
		}

		if (FontTextRecord.Of(font) is var settings && settings != default)
		{
			// Likewise for the weight, letter spacing and line height of the font.
			this.Comment(settings.Write());
		}

		int at = this.Begin(EmfPlusRecordKind.DrawString, (ushort)(flags | fontId));
		this.records.U32(brushId);
		this.records.U32(formatId);
		this.records.I32(text.Length);
		this.records.RectF(layout);
		this.records.Utf16(text);
		this.End(at);

		SizeF size = g.MeasureString(text, font, layout.Size, used);
		RectangleF box = new(layout.Location, size);
		if (layout.Width > 0 && layout.Height > 0)
		{
			box = RectangleF.Union(box, layout);
		}

		this.AddRectBounds(g, box, 0);
		defaultFormat?.Dispose();
		this.gdi?.DrawString(g, text, font, brush, layout, format);
	}

	/// <summary>Records DrawImage as EmfPlusDrawImagePoints.</summary>
	/// <param name="g">The recording graphics.</param>
	/// <param name="image">The image.</param>
	/// <param name="upperLeft">The destination of the upper-left corner of the source.</param>
	/// <param name="upperRight">The destination of the upper-right corner.</param>
	/// <param name="lowerLeft">The destination of the lower-left corner.</param>
	/// <param name="srcRect">The source rectangle in pixels.</param>
	/// <param name="attributes">The image attributes, or <see langword="null"/>.</param>
	public override void DrawImage(Graphics g, Image image, PointF upperLeft, PointF upperRight, PointF lowerLeft, RectangleF srcRect, ImageAttributes? attributes)
	{
		// The format has no colour adjustments (2.2.1.5), so the image is recorded with them applied.
		using Bitmap? adjusted = attributes?.GetColorAdjuster(ColorAdjustType.Bitmap) is null ? null : ApplyColors(image, attributes);
		int imageId = this.UseObject(ObjectKind.Image, b => EmfPlusObjectWriter.WriteImage(b, adjusted ?? image));
		uint attributesId = attributes is null
			? EmfPlusObjectWriter.NoObject
			: (uint)this.UseObject(ObjectKind.ImageAttributes, b => EmfPlusObjectWriter.WriteImageAttributes(b, attributes));

		// GDI+ records every DrawImage as EmfPlusDrawImagePoints, upright destinations included (the record-images golden).
		int at = this.Begin(EmfPlusRecordKind.DrawImagePoints, (ushort)imageId);
		this.records.U32(attributesId);
		this.records.U32((uint)GraphicsUnit.Pixel);
		this.records.RectF(srcRect);
		this.records.I32(3);
		this.records.PointF(upperLeft);
		this.records.PointF(upperRight);
		this.records.PointF(lowerLeft);
		this.End(at);
		PointF lowerRight = new(upperRight.X + lowerLeft.X - upperLeft.X, upperRight.Y + lowerLeft.Y - upperLeft.Y);
		this.AddPointBounds(g, [upperLeft, upperRight, lowerRight, lowerLeft], 0);
		this.gdi?.DrawImage(g, image, upperLeft, upperRight, lowerLeft, srcRect, attributes);
	}

	/// <summary>Returns a copy of an image in its size, with the colour adjustments of the attributes.</summary>
	private static Bitmap ApplyColors(Image image, ImageAttributes attributes)
	{
		// The wrap mode belongs to the drawing.
		using ImageAttributes colors = (ImageAttributes)attributes.Clone();
		colors.SetWrapMode(WrapMode.TileFlipXY);
		Bitmap result = new(image.Width, image.Height, PixelFormat.Format32bppArgb);
		result.SetResolution(image.HorizontalResolution, image.VerticalResolution);
		using Graphics g = Graphics.FromImage(result);
		g.CompositingMode = CompositingMode.SourceCopy;
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, colors);
		return result;
	}

	// ---------------------------------------------------------------- assembly

	/// <summary>
	/// Assembles the enhanced metafile: EMR_HEADER, the EMR_COMMENT records with the EmfPlusHeader and the records,
	/// EmfPlusEndOfFile, the GDI records of a dual metafile, and EMR_EOF; or EMR_HEADER, the GDI records and EMR_EOF for
	/// an EMF only metafile.
	/// </summary>
	/// <param name="frame">
	/// The picture frame in reference device pixels, or an empty rectangle for the bounds of the drawing.
	/// </param>
	/// <param name="description">The description, or <see langword="null"/>.</param>
	/// <returns>The bytes of the metafile.</returns>
	public byte[] Finish(RectangleF frame, string? description)
	{
		if (this.gdi is { } emfOnly && this.type == EmfType.EmfOnly)
		{
			return emfOnly.Finish(frame, description);
		}

		this.Empty(EmfPlusRecordKind.EndOfFile, 0);
		RectangleF? drawn = this.hasBounds ? this.bounds : null;
		if (this.gdi?.Bounds is { } gdiBounds)
		{
			drawn = drawn is { } b ? RectangleF.Union(b, gdiBounds) : gdiBounds;
		}

		// The bounds of the drawing, inclusive, in reference device pixels; (0, 0, -1, -1) when nothing was drawn.
		Rectangle? deviceBounds = null;
		if (drawn is { } d)
		{
			deviceBounds = Rectangle.FromLTRB(ClampInt(MathF.Floor(d.Left)), ClampInt(MathF.Floor(d.Top)), ClampInt(MathF.Ceiling(d.Right)), ClampInt(MathF.Ceiling(d.Bottom)));
		}

		if (frame.Width <= 0 || frame.Height <= 0)
		{
			frame = deviceBounds ?? RectangleF.Empty;
		}

		EmfPlusBuffer file = new(this.records.Length + 512 + (this.gdi?.Records.Length ?? 0));
		WriteEmfHeader(file, this.Device, deviceBounds, frame, description, this.gdi is null ? 1 : EmfGdiWriter.Handles);
		int records = 1;

		// The EMF+ records, in EMR_COMMENT records of at most about 60 KB (a larger record goes alone in its comment);
		// the first holds the EmfPlusHeader first.
		MetafileReferenceDevice device = this.Device;
		EmfPlusBuffer header = new(28);
		header.U16((ushort)EmfPlusRecordKind.Header);
		header.U16(this.gdi is null ? (ushort)0 : (ushort)1); // dual: the GDI records follow
		header.U32(28);
		header.U32(16);
		header.U32(EmfPlusObjectWriter.GraphicsVersion);
		header.U32(device.IsDisplay ? 1u : 0u); // EmfPlusFlags: V, a video display reference device
		header.U32((uint)MathF.Round(device.DpiX));
		header.U32((uint)MathF.Round(device.DpiY));

		ReadOnlySpan<byte> all = this.records.Span;
		int position = 0;
		bool first = true;
		while (first || position < all.Length)
		{
			int end = position;
			int budget = first ? MaxCommentData - 28 : MaxCommentData;
			while (end < all.Length)
			{
				int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(all[(end + 4)..]);
				if (end > position && end + size - position > budget)
				{
					break;
				}

				end += size;
			}

			int dataSize = 4 + (first ? 28 : 0) + (end - position);
			file.U32(EmfHeader.CommentRecordType);
			file.U32((uint)(12 + dataSize));
			file.U32((uint)dataSize);
			file.U32(EmfHeader.EmfPlusIdentifier);
			if (first)
			{
				file.Bytes(header.Span);
			}

			file.Bytes(all[position..end]);
			records++;
			position = end;
			first = false;
		}

		if (this.gdi is { } dual)
		{
			// The GDI records of a dual metafile, after the EMF+ records: GDI+ plays the EMF+ records, GDI these.
			file.Bytes(dual.Records);
			records += dual.RecordCount;
		}

		WriteEmfEof(file);
		records++;
		file.PatchU32(48, (uint)file.Length);
		file.PatchU32(52, (uint)records);
		return file.ToArray();
	}

	/// <summary>
	/// Writes an EMR_HEADER ([MS-EMF] 2.3.4.2) with the extensions 1 and 2 (108 bytes) and the description; the size of
	/// the file (offset 48) and the number of records (offset 52) are patched by the caller.
	/// </summary>
	/// <param name="file">The file.</param>
	/// <param name="device">The reference device.</param>
	/// <param name="deviceBounds">The bounds of the drawing in device pixels (exclusive), or <see langword="null"/>.</param>
	/// <param name="frame">The picture frame, in reference device pixels.</param>
	/// <param name="description">The description, or <see langword="null"/>.</param>
	/// <param name="handles">The number of entries of the object table, the reserved index 0 included.</param>
	internal static void WriteEmfHeader(EmfPlusBuffer file, MetafileReferenceDevice device, Rectangle? deviceBounds, RectangleF frame, string? description, int handles)
	{
		// The frame in 0.01 mm, at the resolution of the reference device, inclusive-inclusive ([MS-EMF] 2.2.9): the
		// right and bottom edges are the last pixel inside the frame. GDI+ reads MetafileHeader.Bounds as the frame
		// converted to pixels, rounded, plus one (inclusive): an exclusive frame of 6350 x 4445 (240 x 168 pixels) and one
		// of 6343 x 4438 both read as 241 x 169 (the Windows interop checker), while GDI+'s own 240 x 168 recordings read
		// as 240 x 168. So on a display the right edge is the start of the last pixel, (Right - 1) pixels, rounded down
		// to whole 0.01 mm: just under a whole pixel, it reads back the same whether the reader rounds or takes the
		// ceiling. Against a printer GDI+ writes the frame it was given (a Letter page of a print preview, 21590 x 27940,
		// reads as 5099 x 6610 pixels with "Microsoft Print to PDF": the printing probe).
		float hundredthsX = 2540F / device.DpiX, hundredthsY = 2540F / device.DpiY;
		float last = device.IsDisplay ? 1F : 0F;
		int frameLeft = ClampInt(MathF.Round(frame.Left * hundredthsX));
		int frameTop = ClampInt(MathF.Round(frame.Top * hundredthsY));
		int frameRight = Math.Max(frameLeft, ClampInt(device.IsDisplay ? MathF.Floor((frame.Right - last) * hundredthsX) : MathF.Round(frame.Right * hundredthsX)));
		int frameBottom = Math.Max(frameTop, ClampInt(device.IsDisplay ? MathF.Floor((frame.Bottom - last) * hundredthsY) : MathF.Round(frame.Bottom * hundredthsY)));

		string? text = string.IsNullOrEmpty(description) ? null : description + "\0";
		file.U32(EmfHeader.HeaderRecordType);
		file.U32(0); // Size, patched
		if (deviceBounds is { } b)
		{
			file.I32(b.Left);
			file.I32(b.Top);
			file.I32(b.Right - 1);
			file.I32(b.Bottom - 1);
		}
		else
		{
			file.I32(0);
			file.I32(0);
			file.I32(-1);
			file.I32(-1);
		}

		file.I32(frameLeft);
		file.I32(frameTop);
		file.I32(frameRight);
		file.I32(frameBottom);
		file.U32(EmfHeader.Signature);
		file.U32(0x00010000); // Version
		file.U32(0); // Bytes, patched
		file.U32(0); // Records, patched
		file.U16((ushort)handles);
		file.U16(0);
		file.I32(text?.Length ?? 0);
		file.U32(text is null ? 0u : 108u);
		file.U32(0); // nPalEntries
		file.I32(device.Width);
		file.I32(device.Height);
		file.I32(device.WidthMillimeters);
		file.I32(device.HeightMillimeters);
		file.U32(0); // cbPixelFormat
		file.U32(0); // offPixelFormat
		file.U32(0); // bOpenGL
		file.I32(device.WidthMicrometers);
		file.I32(device.HeightMicrometers);
		if (text is not null)
		{
			file.Utf16(text);
			file.Align4();
		}

		file.PatchU32(4, (uint)file.Length);
	}

	/// <summary>Writes EMR_EOF ([MS-EMF] 2.3.4.1): nPalEntries, offPalEntries, SizeLast.</summary>
	/// <param name="file">The file.</param>
	internal static void WriteEmfEof(EmfPlusBuffer file)
	{
		file.U32(14);
		file.U32(20);
		file.U32(0);
		file.U32(16);
		file.U32(20);
	}

	// ---------------------------------------------------------------- helpers

	private static int ClampInt(float v) => MathCompat.IsFinite(v) ? (int)MathCompat.Clamp(v, -(1 << 28), 1 << 28) : 0;

	/// <summary>Returns the points and types of rectangles as closed figures.</summary>
	private static (PointF[] Points, byte[] Types) RectanglePath(ReadOnlySpan<RectangleF> rects)
	{
		PointF[] points = new PointF[rects.Length * 4];
		byte[] types = new byte[rects.Length * 4];
		for (int i = 0; i < rects.Length; i++)
		{
			RectangleF r = rects[i];
			points[i * 4] = new PointF(r.Left, r.Top);
			points[(i * 4) + 1] = new PointF(r.Right, r.Top);
			points[(i * 4) + 2] = new PointF(r.Right, r.Bottom);
			points[(i * 4) + 3] = new PointF(r.Left, r.Bottom);
			types[i * 4] = (byte)PathPointType.Start;
			types[(i * 4) + 1] = (byte)PathPointType.Line;
			types[(i * 4) + 2] = (byte)PathPointType.Line;
			types[(i * 4) + 3] = (byte)(PathPointType.Line | PathPointType.CloseSubpath);
		}

		return (points, types);
	}

	/// <summary>Returns the types of a polyline: a start, then lines, the last one closing the figure when asked.</summary>
	private static byte[] PolygonTypes(int count, bool closed)
	{
		byte[] types = new byte[count];
		for (int i = 1; i < count; i++)
		{
			types[i] = (byte)PathPointType.Line;
		}

		if (closed && count > 1)
		{
			types[count - 1] |= (byte)PathPointType.CloseSubpath;
		}

		return types;
	}

	/// <summary>Returns the A flag of a world transformation record: 0x2000 when the operation is appended.</summary>
	private static ushort AppendFlag(MatrixOrder order) => (ushort)(order == MatrixOrder.Append ? 0x2000 : 0);

	/// <summary>Returns the combine mode field of a clip record (bits 8 to 11 of the flags).</summary>
	private static ushort CombineFlags(CombineMode mode) => (ushort)(((int)mode & 0x0F) << 8);

	/// <summary>Returns a bounding margin of the strokes of a pen, in world units.</summary>
	private static float StrokeInflate(Pen pen)
	{
		float half = MathF.Max(pen.Width, 1F) / 2F;
		float join = pen.LineJoin is LineJoin.Miter or LineJoin.MiterClipped ? MathF.Min(MathF.Max(pen.MiterLimit, 1F), 4F) : 1F;
		float cap = pen.StartCap >= LineCap.NoAnchor || pen.EndCap >= LineCap.NoAnchor ? 3F : 1.5F;
		return half * MathF.Max(join, cap);
	}

	/// <summary>Writes the GDI records of a fill or a stroke of a path.</summary>
	private void GdiPath(Graphics g, Brush? brush, Pen? pen, GraphicsPath path)
	{
		if (this.gdi is not { } gdi)
		{
			return;
		}

		PathGeometry geometry = path.ToGeometry();
		if (brush is not null)
		{
			gdi.Fill(g, brush, geometry.Points, geometry.Types, path.FillMode == FillMode.Winding);
		}
		else if (pen is not null)
		{
			gdi.Stroke(g, pen, geometry.Points, geometry.Types);
		}
	}

	/// <summary>Returns the S flag and the brush ID field of a fill: a colour for a solid brush, else an object.</summary>
	private (ushort Flags, uint BrushId) PrepareFill(Graphics g, Brush brush)
	{
		Arguments.ThrowIfNull(brush);
		if (brush.IsDisposed)
		{
			throw new ArgumentException("Parameter is not valid.");
		}

		if (brush is SolidBrush solid)
		{
			return (0x8000, (uint)solid.Color.ToArgb());
		}

		return (0, (uint)this.UseObject(ObjectKind.Brush, b => EmfPlusObjectWriter.WriteBrush(b, brush)));
	}

	/// <summary>Returns the object ID of the pen of a stroke.</summary>
	private int PrepareStroke(Graphics g, Pen pen)
	{
		Arguments.ThrowIfNull(pen);
		return this.UseObject(ObjectKind.Pen, b => EmfPlusObjectWriter.WritePen(b, pen));
	}

	private void WritePoints(ReadOnlySpan<PointF> points)
	{
		this.records.I32(points.Length);
		foreach (PointF p in points)
		{
			this.records.PointF(p);
		}
	}

	/// <summary>
	/// Returns the ID of an object in the table, writing the object first when no entry has the same serialization.
	/// </summary>
	private int UseObject(ObjectKind kind, Action<EmfPlusBuffer> write)
	{
		this.scratch.Clear();
		write(this.scratch);
		this.scratch.Align4();
		ReadOnlySpan<byte> data = this.scratch.Span;
		HashCode hash = default;
		hash.AddBytes(data);
		int code = hash.ToHashCode();
		long now = ++this.useClock;
		int victim = 0;
		for (int i = 0; i < ObjectSlots; i++)
		{
			ref Slot slot = ref this.slots[i];
			if (slot.Data is not null && slot.Kind == kind && slot.Hash == code && data.SequenceEqual(slot.Data))
			{
				slot.LastUse = now;
				return i;
			}

			if (slot.LastUse < this.slots[victim].LastUse)
			{
				victim = i;
			}
		}

		this.slots[victim] = new Slot { Kind = kind, Hash = code, Data = data.ToArray(), LastUse = now };
		this.WriteObject(victim, kind, data);
		return victim;
	}

	/// <summary>Writes an EmfPlusObject record, continued over several records when the object is large.</summary>
	private void WriteObject(int id, ObjectKind kind, ReadOnlySpan<byte> data)
	{
		ushort flags = (ushort)(((int)kind << 8) | id);
		int position = 0;
		while (data.Length - position > MaxObjectChunk)
		{
			int at = this.Begin(EmfPlusRecordKind.Object, (ushort)(flags | 0x8000));
			this.records.U32((uint)data.Length);
			this.records.Bytes(data.Slice(position, MaxObjectChunk));
			this.End(at);
			position += MaxObjectChunk;
		}

		int last = this.Begin(EmfPlusRecordKind.Object, flags);
		this.records.Bytes(data[position..]);
		this.End(last);
	}

	private void Empty(EmfPlusRecordKind kind, ushort flags) => this.End(this.Begin(kind, flags));

	private int Begin(EmfPlusRecordKind kind, ushort flags)
	{
		int at = this.records.Length;
		this.records.U16((ushort)kind);
		this.records.U16(flags);
		this.records.U32(0);
		this.records.U32(0);
		return at;
	}

	private void End(int at)
	{
		this.records.Align4();
		int size = this.records.Length - at;
		this.records.PatchU32(at + 4, (uint)size);
		this.records.PatchU32(at + 8, (uint)(size - 12));
		this.recordCount++;
	}

	private void AddRectBounds(Graphics g, RectangleF rect, float inflate)
		=> this.AddPointBounds(g, [rect.Location, new PointF(rect.Right, rect.Top), new PointF(rect.Right, rect.Bottom), new PointF(rect.Left, rect.Bottom)], inflate);

	private void AddPathBounds(Graphics g, GraphicsPath path, float inflate)
		=> this.AddPointBounds(g, path.ToGeometry().Points, inflate);

	/// <summary>Adds the device bounds of world points (control points included), inflated by a world margin.</summary>
	private void AddPointBounds(Graphics g, ReadOnlySpan<PointF> points, float inflate)
	{
		if (points.Length == 0)
		{
			return;
		}

		Matrix3x2 m = g.GetWorldToDevice();
		float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
		foreach (PointF p in points)
		{
			Vector2 d = Vector2.Transform(new Vector2(p.X, p.Y), m);
			minX = MathF.Min(minX, d.X);
			minY = MathF.Min(minY, d.Y);
			maxX = MathF.Max(maxX, d.X);
			maxY = MathF.Max(maxY, d.Y);
		}

		// The margin in device pixels, along the larger scale of the transformation, plus the antialiasing pixel.
		float scale = MathF.Max(new Vector2(m.M11, m.M12).Length(), new Vector2(m.M21, m.M22).Length());
		float margin = (inflate * scale) + (inflate > 0 ? 1F : 0F);
		if (MathCompat.IsFinite(minX + minY + maxX + maxY + margin))
		{
			this.AddDeviceBounds(RectangleF.FromLTRB(minX - margin, minY - margin, maxX + margin, maxY + margin));
		}
	}

	private void AddDeviceBounds(RectangleF rect)
	{
		if (rect.Width < 0 || rect.Height < 0 || !MathCompat.IsFinite(rect.X + rect.Y + rect.Width + rect.Height))
		{
			return;
		}

		this.bounds = this.hasBounds ? RectangleF.Union(this.bounds, rect) : rect;
		this.hasBounds = true;
	}

	/// <summary>An entry of the object table.</summary>
	private struct Slot
	{
		public ObjectKind Kind;
		public int Hash;
		public byte[]? Data;
		public long LastUse;
	}

	/// <summary>The data of a path written as an object (a closure-free holder of spans).</summary>
	private readonly struct PathData
	{
		private readonly PointF[] points;
		private readonly byte[] types;
		private readonly bool winding;

		public PathData(ReadOnlySpan<PointF> points, ReadOnlySpan<byte> types, bool winding)
		{
			this.points = points.ToArray();
			this.types = types.ToArray();
			this.winding = winding;
		}

		public void Write(EmfPlusBuffer b) => EmfPlusObjectWriter.WritePath(b, this.points, this.types, this.winding);
	}
}
